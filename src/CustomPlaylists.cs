using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MuTing;

public partial class MainWindow
{
    readonly List<SavedPlaylist> playlists = [];
    readonly List<Track> customTracks = [];
    string? customPlaylistName;
    string? queuePlaylistName;

    bool AtCustomRoot => tab == CustomIndex && customPlaylistName == null;

    public sealed class PlaylistSummary(SavedPlaylist playlist, int count)
    {
        public SavedPlaylist Playlist { get; } = playlist;
        public string Name => Playlist.Name;
        public int Count { get; } = count;
        public string CountLabel => Locale.TrackCount(Count);
    }

    SavedPlaylist? FindPlaylist(string? name) => name == null
        ? null : playlists.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    IEnumerable<Track> AllTracks() => library.Concat(favorites).Concat(customTracks).Distinct();

    List<Track> PlaylistSongs(SavedPlaylist playlist)
    {
        var tracks = AllTracks().ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        return playlist.Files
            .Where(key => tracks.ContainsKey(key))
            .Select(key => tracks[key])
            .ToList();
    }

    List<Track> CurrentPlaylistSongs() => FindPlaylist(customPlaylistName) is { } playlist
        ? PlaylistSongs(playlist) : [];

    async Task RestorePlaylists(Preferences saved)
    {
        playlists.Clear();
        customTracks.Clear();
        var known = AllTracks().Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = saved.Playlists.SelectMany(p => p.Files ?? [])
            .Where(key => Path.IsPathFullyQualified(key) && !known.Contains(key) && File.Exists(key))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (extra.Length != 0)
            customTracks.AddRange(await Task.Run(() => extra.Select(key => Track.Read(key, fallback, covers)).ToList()));
        foreach (var source in saved.Playlists ?? [])
        {
            var name = source.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || FindPlaylist(name) != null) continue;
            playlists.Add(new SavedPlaylist
            {
                Name = name,
                Files = (source.Files ?? []).Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            });
        }
    }

    void ShowCustomView(string query)
    {
        if (customPlaylistName != null && FindPlaylist(customPlaylistName) == null)
            customPlaylistName = null;

        if (AtCustomRoot)
        {
            var summaries = playlists.Select(p => new PlaylistSummary(p, PlaylistSongs(p).Count))
                .Where(p => query.Length == 0 || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    PlaylistSongs(p.Playlist).Any(song => MatchesSong(song, query)))
                .ToList();
            PlaylistRows.ItemsSource = summaries;
            Summary.Text = Tr("PlaylistSummary", summaries.Count, summaries.Sum(p => p.Count));
            Summary.ToolTip = null;
        }
        else
        {
            var playlist = FindPlaylist(customPlaylistName)!;
            visible.AddRange(PlaylistSongs(playlist).Where(t => MatchesSong(t, query)));
            Summary.Text = Tr("ListSummary", playlist.Name, visible.Count);
            Summary.ToolTip = playlist.Name;
            FolderBack.Visibility = Visibility.Visible;
            FolderBackText.Text = Tr("AllLists");
        }
    }

    void OpenCustomPlaylist(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlaylistSummary summary }) return;
        customPlaylistName = summary.Name;
        Refresh();
        if (visible.Count != 0) Rows.ScrollIntoView(visible[0]);
    }

    void PlayCustomPlaylist(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlaylistSummary summary }) return;
        var songs = PlaylistSongs(summary.Playlist);
        if (songs.Count == 0) { Notice(Tr("NothingToPlay")); return; }
        customPlaylistName = summary.Name;
        SetQueue(CustomIndex, songs);
        SelectSong(songs[0], true);
    }

    void DeleteCustomPlaylist(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlaylistSummary summary }) return;
        if (!Confirm(Tr("DeleteConfirm", summary.Name), Tr("DeleteTitle"))) return;
        playlists.Remove(summary.Playlist);
        if (string.Equals(queuePlaylistName, summary.Name, StringComparison.OrdinalIgnoreCase))
        {
            queue = [];
            queuePlaylistName = null;
            history.Clear();
        }
        if (string.Equals(customPlaylistName, summary.Name, StringComparison.OrdinalIgnoreCase)) customPlaylistName = null;
        Save();
        Refresh();
    }

    void BackToCustomPlaylists(object sender, RoutedEventArgs e)
    {
        customPlaylistName = null;
        Refresh();
        if (AtCustomRoot && PlaylistRows.Items.Count != 0) PlaylistRows.ScrollIntoView(PlaylistRows.Items[0]);
    }

    bool Confirm(string prompt, string title) => AskText(this, title, prompt, true) != null;

    static string? AskText(Window owner, string title, string prompt, bool confirm = false)
    {
        var dialog = new Window
        {
            Owner = owner, Title = title, Width = 390, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStyle = WindowStyle.ToolWindow, Background = (System.Windows.Media.Brush)Application.Current.FindResource("Surface"),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Ink")
        };
        var box = new TextBox { Margin = new Thickness(0, 9, 0, 15), Height = 32, Padding = new Thickness(9, 5, 9, 5),
            FontSize = 14, MaxLength = 50 };
        box.SetResourceReference(Control.ForegroundProperty, "Ink");
        box.SetResourceReference(Control.BackgroundProperty, "Soft");
        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 12) };
        panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new(0,0,0,confirm ? 16 : 0) });
        if (!confirm) panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { IsCancel = true, Content = Tr(confirm ? "No" : "Cancel"), Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = Tr(confirm ? "Yes" : "OK"), Padding = new Thickness(18, 0, 18, 0), Style = (Style)Application.Current.FindResource("Primary") };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        ok.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.Loaded += (_, _) =>
        {
            if (confirm) cancel.Focus();
            else { box.Focus(); box.SelectAll(); }
        };
        if (!confirm) dialog.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) dialog.DialogResult = true; };
        return dialog.ShowDialog() == true ? box.Text.Trim() : null;
    }

    void CreatePlaylist(object sender, RoutedEventArgs e) => CreatePlaylistForTracks([]);

    void CreatePlaylistForTracks(IEnumerable<Track> tracks)
    {
        var name = AskText(this, Tr("CreateTitle"), Tr("EnterName"));
        if (string.IsNullOrWhiteSpace(name)) return;
        if (playlists.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Notice(Tr("NameUsed"));
            return;
        }
        var playlist = new SavedPlaylist { Name = name };
        playlist.Files.AddRange(tracks.Select(track => track.Key).Distinct(StringComparer.OrdinalIgnoreCase));
        playlists.Add(playlist);
        customPlaylistName = name;
        Save();
        Switch(CustomIndex);
        if (playlist.Files.Count != 0) Notice(Tr("AddedList", playlist.Files.Count, name));
    }

    void CreatePlaylistFor(Track track) => CreatePlaylistForTracks([track]);

    void ShowAddToPlaylistMenu(FrameworkElement owner, Track track)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var playlist in playlists)
        {
            var item = new MenuItem { Header = playlist.Name, IsEnabled = !playlist.Files.Contains(track.Key, StringComparer.OrdinalIgnoreCase) };
            item.Click += (_, _) =>
            {
                playlist.Files.Add(track.Key);
                Save();
                if (tab == CustomIndex) Refresh();
                Notice(item.IsEnabled ? Tr("AddedTo", playlist.Name) : Tr("Duplicate"));
            };
            menu.Items.Add(item);
        }
        if (playlists.Count != 0) menu.Items.Add(new Separator());
        var create = new MenuItem { Header = Tr("CreateMore") };
        create.Click += (_, _) => CreatePlaylistFor(track);
        menu.Items.Add(create);
        menu.IsOpen = true;
    }

    void AddToPlaylist(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Track track } owner)
            ShowAddToPlaylistMenu(owner, track);
    }

    void RemoveFromPlaylist(Track track)
    {
        RemoveFromPlaylist([track]);
    }

    void RemoveFromPlaylist(IEnumerable<Track> tracks)
    {
        var playlist = FindPlaylist(customPlaylistName);
        if (playlist == null) return;
        var keys = tracks.Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        playlist.Files.RemoveAll(keys.Contains);
        customTracks.RemoveAll(track => keys.Contains(track.Key) && !library.Contains(track) && !favorites.Contains(track) &&
            !playlists.Any(other => other != playlist && other.Files.Contains(track.Key, StringComparer.OrdinalIgnoreCase)));
        if (queueTab == CustomIndex && string.Equals(queuePlaylistName, playlist.Name, StringComparison.OrdinalIgnoreCase))
            queue.RemoveAll(t => keys.Contains(t.Key));
        Save();
        Refresh();
        Notice(Tr("RemovedFrom", playlist.Name, keys.Count));
    }

    void SortPlaylistByFolder(object? sender, RoutedEventArgs e)
    {
        if (library.Count < 2) { Notice(Tr("TooFew")); return; }
        var sorted = library.OrderBy(t => Path.GetDirectoryName(t.Path), PathComparer)
            .ThenBy(t => Path.GetFileName(t.Path), PathComparer).ToList();
        if (library.SequenceEqual(sorted)) { Notice(Tr("SortedAlready")); return; }
        library.Clear();
        library.AddRange(sorted);
        if (queueTab == 0)
        {
            var queued = queue.ToHashSet();
            queue = library.Where(queued.Contains).ToList();
        }
        Refresh();
        Save();
        Notice(Tr("Sorted"));
    }
}
