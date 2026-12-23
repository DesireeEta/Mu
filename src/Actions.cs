using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MuTing;
public partial class MainWindow
{
    async void AddFiles(object? sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Tr("ImportTitle"),
            Filter = Tr("MusicFilter", Library.Music, Library.Music),
            Multiselect = true
        };
        if (dlg.ShowDialog(this) == true) await Import(dlg.FileNames);
    }
    async void AddFolder(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Tr("PickMusic"), Multiselect = true };
        if (dlg.ShowDialog(this) == true) await Import(dlg.FolderNames);
    }
    async void OnDrop(object sender, DragEventArgs e)
    {
        if (Overlay.IsVisible) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        if (paths.Length == 1 && LyricsFile.Accepts(paths[0]) && current != null)
        {
            ShowDetails(true, false);
            await LoadLyricsForCurrent(paths[0]);
        }
        else await Import(paths);
    }
    void Export()
    {
        if (visible.Count == 0) { Notice(Tr("EmptyList")); return; }
        var save = new SaveFileDialog { Title = Tr("Export"), Filter = Tr("ExportFilter"), FileName = tab == 1 ? Tr("Favorites") : Tr("ExportName") };
        if (save.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllLines(save.FileName, visible.Select(t => t.Path).Prepend("#EXTM3U"), new UTF8Encoding(false));
            Notice(Tr("Exported"));
        }
        catch { Notice(Tr("ExportError")); }
    }
    void Like(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Track t }) return;
        ToggleFavorite(t);
    }
    void ToggleFavorite(Track t)
    {
        if (t.Liked)
        {
            Remove([t], 1);
            return;
        }
        t.Liked = true;
        favorites.Add(t);
        if (queueTab == 1 && queue.Count + 1 == favorites.Count) queue.Add(t);
        if (tab == 1) Refresh();
        Save();
    }

    void RemoveRow(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Track t }) return;
        if (tab is 0 or 1) Remove([t], tab);
        else if (tab == CustomIndex) RemoveFromPlaylist(t);
    }

    void Remove(IEnumerable<Track> items, int origin = 0)
    {
        var source = Source(origin);
        var removing = items.ToHashSet();
        removing.IntersectWith(source);
        if (removing.Count == 0) return;
        if (origin == 0)
        {
            foreach (var track in removing)
                if (playlists.Any(p => p.Files.Contains(track.Key, StringComparer.OrdinalIgnoreCase)) && !customTracks.Contains(track))
                    customTracks.Add(track);
            preferences.SkippedSongs.AddRange(removing.Where(t => preferences.MusicFolders.Any(root => InsideFolder(t.Path, root))).Select(t => t.Path));
        }
        source.RemoveAll(removing.Contains);
        if (origin == 1)
            foreach (var t in removing) t.Liked = false;

        // 在另一个列表中移除歌曲时，不打断当前队列。
        if (queueTab == origin || (origin == 0 && queueTab == FolderIndex))
        {
            int oldIndex = current == null ? -1 : queue.IndexOf(current);
            queue.RemoveAll(removing.Contains);
            history.Clear();
            if (current != null && removing.Contains(current))
            {
                if (queue.Count == 0) ClearSong();
                else SelectSong(queue[Math.Clamp(oldIndex, 0, queue.Count - 1)], false);
            }
        }
        Refresh();
        Save();
        Notice(origin == 1 ? Tr("Unliked") :
            removing.Any(t => t.Liked) ? Tr("RemovedLiked", removing.Count) :
            Tr("RemovedFiles", removing.Count));
    }

    void ReturnToPlaylist(Track t)
    {
        if (library.Contains(t)) return;
        t.ManuallyAdded = true;
        library.Add(t);
        if (queueTab == 0 && queue.Count + 1 == library.Count) queue.Add(t);
        Save();
        Notice(Tr("Returned"));
    }

    void Menu(FrameworkElement owner, bool atMouse, params (string title, Action run)[] options)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = atMouse
            ? System.Windows.Controls.Primitives.PlacementMode.MousePoint : System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (title, action) in options)
        {
            if (title.Length == 0) continue;
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    void SongMenu(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Track t } row) return;
        e.Handled = true;
        Menu(row, true, (Tr("PlayThis"), () => StartQueue(t)),
            (tab == 1 ? Tr("RemoveLiked") : t.Liked ? Tr("Unlike") : Tr("Favorite"), () => ToggleFavorite(t)),
            (playlists.Count == 0 ? Tr("CreateAdd") : Tr("PlaylistAdd"), () => ShowAddToPlaylistMenu(row, t)),
            (tab == 1 && !library.Contains(t) ? Tr("Restore") : "", () => ReturnToPlaylist(t)),
            (Tr("FileInfo"), () => OpenInformation(t)),
            (tab == 0 ? Tr("RemoveLibrary") : tab == CustomIndex ? Tr("RemoveThis") : "", (Action)(() =>
                {
                    if (tab == CustomIndex) RemoveFromPlaylist(t);
                    else Remove([t]);
                })));
    }
    void ShowMenu(object sender, RoutedEventArgs e)
    {
        Menu((FrameworkElement)sender, false,
            (Tr("Locate"), Locate),
            (Tr("Export"), Export),
            (tab == 0 ? Tr("SortFolders") : "", () => SortPlaylistByFolder(null, new())),
            (tab == 0 && library.Count > 0 ? Tr("ClearLibrary") : "", () =>
            {
                if (Confirm(Tr("ClearConfirm", library.Count), Tr("ClearLibrary"))) Remove(library);
            }),
            (Tr("GuideMenu"), OpenGuide),
            (Tr("Exit"), Quit));
    }
    void Locate()
    {
        if (current == null) { Notice(Tr("NoSelection")); return; }
        bool inSource = queueTab == CustomIndex
            ? FindPlaylist(queuePlaylistName) is { } queuedPlaylist && PlaylistSongs(queuedPlaylist).Contains(current)
            : Source(queueTab).Contains(current);
        if (queueTab == FolderIndex && inSource) browseFolder = Path.GetDirectoryName(current.Path);
        if (queueTab == CustomIndex && inSource) customPlaylistName = queuePlaylistName;
        Switch(inSource ? queueTab : library.Contains(current) ? 0 : 1);
        Rows.ScrollIntoView(current);
    }
    void Notice(string text)
    {
        ToastText.Text = text;
        Toast.Visibility = Visibility.Visible;
        notices.Stop();
        notices.Start();
    }
    void TabChanged(object sender, RoutedEventArgs e)
    {
        if (sender == LibraryTab && tab == FolderIndex) browseFolder = null;
        if (sender == CustomTab && tab == CustomIndex) customPlaylistName = null;
        Switch(sender == LibraryTab ? 0 : sender == LikedTab ? 1 : CustomIndex);
    }

    void LibraryViewChanged(object sender, RoutedEventArgs e)
    {
        if (sender == FoldersView)
        {
            browseFolder = null;
            Switch(FolderIndex);
        }
        else if (sender == AllSongsView) Switch(0);
    }
    void ResetFilter(object? sender, RoutedEventArgs e) { Search.Clear(); Keyboard.ClearFocus(); }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResetSearch.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }
    void EmptyClicked(object sender, RoutedEventArgs e)
    {
        if (Search.Text.Length > 0) ResetFilter(sender, e);
        else if (tab == 1) Switch(0);
        else if (tab == CustomIndex && AtCustomRoot) CreatePlaylist(sender, e);
        else AddFiles(sender, e);
    }

    void BeginSeek(object sender, MouseButtonEventArgs e)
    {
        seeking = Seek.CaptureMouse();
        DragSeek(sender, e);
        e.Handled = true;
    }
    void DragSeek(object sender, MouseEventArgs e)
    {
        if (!seeking || e.LeftButton != MouseButtonState.Pressed) return;
        var progress = (e.GetPosition(Seek).X - 6) / Math.Max(1, Seek.ActualWidth - 12);
        Seek.Value = Math.Clamp(progress, 0, 1) * Seek.Maximum;
        e.Handled = true;
    }
    void EndSeek(object sender, MouseButtonEventArgs e)
    {
        if (!seeking) return;
        seeking = false;
        Jump(Seek.Value);
        Seek.ReleaseMouseCapture();
        e.Handled = true;
    }
    void SeekCaptureLost(object sender, MouseEventArgs e)
    {
        if (seeking) { seeking = false; Jump(Seek.Value); }
    }
    void SeekMoved(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating || !ready) return;
        if (seeking) Elapsed.Text = Track.Clock(Seek.Value);
        else Jump(Seek.Value);
    }
    void Jump(double value)
    {
        if (current == null || current.Seconds <= 0) return;
        if (previewingLyrics) FollowLyrics();
        SetPosition(Math.Clamp(value, 0, Math.Max(0, current.Seconds - .1)));
        try { player.Seek(position); }
        catch { Notice(Tr("SeekError")); }
    }
    void ApplyVolume()
    {
        var v = Math.Round(Volume.Value);
        player.Volume = v;
        Speaker.Data = (Geometry)FindResource(v == 0 ? "MutedIcon" : "SoundIcon");
        VolumeText.Text = $"{v:0}%";
        if (v > 0) lastVolume = v;
    }
    void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (player != null && VolumeText != null) ApplyVolume();
    }
    void Mute(object? sender, RoutedEventArgs e) => Volume.Value = Math.Round(Volume.Value) == 0 ? lastVolume : 0;
    void Keys(object sender, KeyEventArgs e)
    {
        if (Overlay.IsVisible)
        {
            if (e.Key == Key.Escape) { CloseOverlay(); e.Handled = true; }
            return;
        }
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (ctrl && e.Key == Key.F)
        {
            ShowDetails(false);
            if (IsManaging) EndManagement();
            Search.Focus();
            Search.SelectAll();
        }
        else if (ctrl && e.Key == Key.O) AddFiles(null, e);
        else if (e.Key == Key.Escape && heldTrack != null) CancelMove();
        else if (e.Key == Key.Escape && previewingLyrics) FollowLyrics();
        else if (e.Key == Key.Escape && InDetails) ShowDetails(false);
        else if (e.Key == Key.Escape && IsManaging) EndManagement();
        else if (e.Key == Key.Escape && Search.Text.Length == 0 && tab == FolderIndex && browseFolder != null)
            BackToFolders(sender, e);
        else if (e.Key == Key.Escape) ResetFilter(null, e);
        else if (Search.IsKeyboardFocusWithin)
        {
            if (e.Key != Key.Enter) return;
            PlayList(null, e);
            Keyboard.ClearFocus();
        }
        else if (Keyboard.Modifiers == ModifierKeys.None || ctrl)
        {
            switch (e.Key)
            {
                case Key.Space: case Key.MediaPlayPause: PlayPause(null, e); break;
                case Key.MediaPreviousTrack: case Key.Left when ctrl: Advance(-1); break;
                case Key.MediaNextTrack: case Key.Right when ctrl: Advance(1); break;
                case Key.Left: Jump(position - 5); break;
                case Key.Right: Jump(position + 5); break;
                case Key.Up: Volume.Value += 5; break;
                case Key.Down: Volume.Value -= 5; break;
                case Key.M: Mute(null, e); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }
    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Exit(object sender, RoutedEventArgs e)
    {
        if (!TryHideToTray()) Quit();
    }
}
