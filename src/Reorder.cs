using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MuTing;
public partial class MainWindow
{
    Track? heldTrack;
    Point pressedAt;
    bool dragging;
    ScrollViewer? viewport;
    double rowHeight;
    readonly DispatcherTimer dragScroll = new() { Interval = TimeSpan.FromMilliseconds(35) };

    static ScrollViewer? FindViewport(DependencyObject parent)
    {
        if (parent is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindViewport(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
        return null;
    }
    void PressRow(object sender, MouseButtonEventArgs e)
    {
        if (!ready || IsManaging || tab is not (0 or 1) && tab != CustomIndex || sender is not Button { DataContext: Track track } button) return;
        if (ItemsControl.ContainerFromElement(Rows, button) is not ListBoxItem row) return;
        viewport ??= FindViewport(Rows);
        if (viewport == null || row.ActualHeight <= 0) return;
        button.Focus();
        if (!Lists.CaptureMouse() || !Lists.IsMouseCaptured) return;
        pressedAt = e.GetPosition(Rows);
        heldTrack = track;
        rowHeight = row.ActualHeight;
        e.Handled = true;
    }
    void MoveRow(object sender, MouseEventArgs e)
    {
        if (heldTrack == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { CancelMove(); return; }
        UpdateMove(e.GetPosition(Rows));
        e.Handled = true;
    }
    void UpdateMove(Point point)
    {
        if (!dragging)
        {
            if (Math.Abs(point.Y - pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(point.X - pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            dragging = true;
            Lists.Cursor = Cursors.SizeNS;
            dragScroll.Start();
        }
        ShowDropLine(point);
    }
    void AutoScroll(object? sender, EventArgs e)
    {
        if (!dragging || viewport == null) return;
        var point = Mouse.GetPosition(Rows);
        if (point.X < 0 || point.X > Rows.ActualWidth) return;
        var delta = point.Y < 26 ? -15 : point.Y > Rows.ActualHeight - 26 ? 15 : 0;
        if (delta == 0) return;
        viewport.ScrollToVerticalOffset(viewport.VerticalOffset + delta);
        ShowDropLine(point);
    }
    int Slot(double y) => Math.Clamp((int)Math.Floor((y + viewport!.VerticalOffset) / rowHeight + .5), 0, visible.Count);
    bool InRows(Point p) => p.X >= 0 && p.X <= Rows.ActualWidth && p.Y >= 0 && p.Y <= Rows.ActualHeight;
    void ShowDropLine(Point point)
    {
        DropLine.Visibility = InRows(point) ? Visibility.Visible : Visibility.Collapsed;
        var y = Slot(point.Y) * rowHeight - viewport!.VerticalOffset;
        DropLine.Margin = new Thickness(4, Math.Clamp(y - 1, 0, Math.Max(0, Rows.ActualHeight - 3)), 12, 0);
    }
    void ReleaseRow(object sender, MouseButtonEventArgs e)
    {
        if (heldTrack == null) return;
        FinishMove(e.GetPosition(Rows));
        e.Handled = true;
    }
    void FinishMove(Point point)
    {
        if (heldTrack is not { } track) return;
        var move = dragging;
        var slot = Slot(point.Y);
        CancelMove();
        if (!InRows(point) || !visible.Contains(track)) return;
        if (move) Reorder(track, slot);
        else if (Math.Abs(point.Y - pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) StartQueue(track);
    }
    void CancelMove()
    {
        heldTrack = null;
        dragging = false;
        dragScroll.Stop();
        DropLine.Visibility = Visibility.Collapsed;
        Lists.ClearValue(CursorProperty);
        if (Lists.IsMouseCaptured) Lists.ReleaseMouseCapture();
    }
    void Reorder(Track track, int slot)
    {
        int from = visible.IndexOf(track);
        if (from < 0 || tab is not (0 or 1) && tab != CustomIndex || slot < 0 || slot > visible.Count) return;
        int to = slot > from ? slot - 1 : slot;
        if (to == from) return;
        var matches = visible.ToHashSet();
        visible.RemoveAt(from);
        visible.Insert(to, track);
        List<Track> reorderedSource;
        // 搜索时只重排命中的位置，保留其他歌曲的位置。
        if (tab == CustomIndex)
        {
            var playlist = FindPlaylist(customPlaylistName);
            if (playlist == null) return;
            var source = PlaylistSongs(playlist);
            for (int i = 0, n = 0; i < source.Count; ++i)
                if (matches.Contains(source[i])) source[i] = visible[n++];
            var order = source.Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            playlist.Files = source.Select(t => t.Key).Concat(playlist.Files.Where(k => !order.Contains(k))).ToList();
            reorderedSource = source;
        }
        else
        {
            var source = Source(tab);
            for (int i = 0, n = 0; i < source.Count; ++i)
                if (matches.Contains(source[i])) source[i] = visible[n++];
            reorderedSource = source;
        }
        if (queueTab == tab)
        {
            var queued = queue.ToHashSet();
            queue = reorderedSource.Where(queued.Contains).ToList();
        }
        Refresh();
        Rows.ScrollIntoView(track);
        Save();
    }
}
