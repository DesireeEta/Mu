using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MuTing;
public partial class MainWindow : Window
{
    readonly List<Track> library = [], favorites = [], visible = [];
    readonly Stack<Track> history = new();
    List<Track> queue = [];
    Track? current;
    readonly Playback player;
    readonly DispatcherTimer pulse = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly DispatcherTimer notices = new() { Interval = TimeSpan.FromSeconds(3) };
    static readonly string[] modes = ["Sequential", "RepeatAll", "RepeatOne", "Shuffle"];
    readonly string[] symbols = [
        "M2 5H21M2 12H21M2 19H13M17 16L21 19L17 22",
        "M19 6H6Q2 6 2 10V13M15 2L19 6L15 10M5 18H18Q22 18 22 14V11M9 14L5 18L9 22",
        "M19 6H6Q2 6 2 10V13M16 3L19 6L16 9M5 18H18Q22 18 22 14V11M8 15L5 18L8 21M10 11L12 9V15",
        "M2 5H5C12 5 12 19 19 19H22M18 15L22 19L18 23M2 19H5Q8 19 10 15M14 9Q16 5 19 5H22M18 1L22 5L18 9"];
    readonly BitmapSource fallback;
    readonly Preferences preferences;
    readonly bool test = Environment.GetCommandLineArgs().Contains("--test-ui");
    int tab, queueTab, mode;
    bool seeking, updating, ready, closed, importing;
    double position, lastVolume;
    readonly string storage;

    public MainWindow()
    {
        if (test)
        {
            ShowActivated = false;
            ShowInTaskbar = false;
        }
        var restartTest = test && Environment.GetCommandLineArgs().Contains("--restore-test");
        storage = test ? Path.GetFullPath(restartTest ? ".build/重启验证.json" : ".build/测试记录.json") : Preferences.Location;
        bool orderTest = test && Environment.GetCommandLineArgs().Contains("--order-test");
        if (orderTest) storage = Path.GetFullPath(".build/排序验证.json");
        bool visualsTest = test && Environment.GetCommandLineArgs().Contains("--appearance-test");
        bool visualsRestart = test && Environment.GetCommandLineArgs().Contains("--appearance-restore");
        if (visualsTest || visualsRestart) storage = Path.GetFullPath(".build/外观验证.json");
        bool scanRestart = test && Environment.GetCommandLineArgs().Contains("--scan-restore");
        if (scanRestart || test && Environment.GetCommandLineArgs().Contains("--scan-test"))
            storage = Path.GetFullPath(".build/扫描验证.json");
        preferences = !test ? Preferences.LoadWithLegacy(storage)
            : restartTest || orderTest || visualsRestart || scanRestart ? Preferences.Load(storage) : new();
        preferences.Lyrics ??= new();
        preferences.CoverDirectory ??= "";
        preferences.Language = Locale.Normalize(preferences.Language);
        Locale.Apply(preferences.Language);
        InitializeComponent();
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Locale.Culture.Name);
        ConfigurePanels();
        Application.Current.SessionEnding += (_, _) => exiting = true;
        scanDelay.Tick += RunPendingScan;
        fallback = CreateDefaultCover();
        dragScroll.Tick += AutoScroll;
        visualClock.Tick += VisualTick;
        lyricReturn.Tick += (_, _) => FollowLyrics();
        Lists.LostMouseCapture += (_, _) => { if (heldTrack != null && !Lists.IsMouseCaptured) CancelMove(); };
        player = new Playback(Dispatcher);
        player.Ended += fault =>
        {
            if (fault) { Notice(Tr("Interrupted")); SetPosition(0); UpdateControls(); }
            else Advance(1, true);
        };
        pulse.Tick += (_, _) => { if (!seeking && player.Playing) SetPosition(player.Position); };
        notices.Tick += (_, _) => { Toast.Visibility = Visibility.Collapsed; notices.Stop(); };
        SizeChanged += (_, _) => LayoutAlbum();
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(0);
        MaxHeight = SystemParameters.WorkArea.Height + 16;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 18);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 18);
        ((Grid)AlbumPanel.Parent).SizeChanged += (_, _) => LayoutAlbum();
    }

    void LayoutAlbum()
    {
        var body = (Grid)AlbumPanel.Parent;
        double edge = Math.Floor(Math.Min(body.ColumnDefinitions[0].ActualWidth, body.ActualHeight - 100));
        if (edge < 1) return;
        AlbumPanel.Width = Cover.Width = Cover.Height = edge;
    }

    async void Start(object sender, RoutedEventArgs e)
    {
        if (ready) return;
        try
        {
            LayoutAlbum();
            Volume.Value = test ? 0 : Math.Clamp(preferences.Volume, 0, 100);
            ApplyVolume();
            lastVolume = Math.Clamp(preferences.Unmute, 1, 100);
            mode = Math.Clamp(preferences.Mode, 0, modes.Length - 1);
            PaintMode();
            covers = await Task.Run(() => CoverPool.Scan(preferences.CoverDirectory));
            await RestoreLists(preferences);
            if (closed) return;
            browseFolder = preferences.BrowseFolder;
            customPlaylistName = preferences.CustomPlaylist;
            Switch(preferences.Tab is 1 or FolderIndex or CustomIndex ? preferences.Tab : 0);
            var saved = AllTracks().FirstOrDefault(t => t.Key == preferences.Last);
            var track = saved ?? visible.FirstOrDefault();
            if (track != null)
            {
                var origin = preferences.QueueTab ?? tab;
                string? folder = saved == null ? browseFolder : preferences.QueueFolder;
                string query = saved == null ? "" : preferences.FolderQueueQuery ?? "";
                if (origin == CustomIndex) customPlaylistName = preferences.QueuePlaylist;
                var restored = origin == FolderIndex ? FolderSongs(folder, query) : Source(origin);
                if (!restored.Contains(track))
                {
                    origin = library.Contains(track) ? 0 : 1;
                    restored = Source(origin);
                }
                SetQueue(origin, restored, folder, query);
                SelectSong(track, false, track == saved ? preferences.Offset : 0);
            }
            else ClearSong();
            ready = true;
            pulse.Start();
            var inputs = Environment.GetCommandLineArgs().Skip(1).Where(s => File.Exists(s) || Directory.Exists(s)).ToArray();
            if (inputs.Length != 0) await Import(inputs, true);
            if (preferences.AutoScan && preferences.MusicFolders.Count != 0)
            {
                ConfigureWatchers();
                await ScanMusic(ScanAction.Automatic);
            }
            if (test) await TestPlayer();
        }
        catch (Exception ex)
        {
            if (test) { File.WriteAllText(".build/result.txt", ex.ToString()); Close(); }
            else Notice(Tr("RestoreFailed"));
        }
    }
    List<Track> Source(int index) => index switch
    {
        0 => library,
        1 => favorites,
        FolderIndex => FolderSongs(null),
        CustomIndex => CurrentPlaylistSongs(),
        _ => library
    };

    void SetQueue(int origin, IEnumerable<Track> tracks, string? folder = null, string query = "")
    {
        queueTab = origin;
        queueFolder = origin == FolderIndex ? folder : null;
        folderQueueQuery = origin == FolderIndex ? query : "";
        queuePlaylistName = origin == CustomIndex ? customPlaylistName : null;
        queue = [.. tracks];
        history.Clear();
    }

    async Task RestoreLists(Preferences saved)
    {
        library.Clear();
        favorites.Clear();
        await LoadBatch(saved.Files, true);
        var manual = saved.ManualFiles?.ToHashSet(PathComparer);
        foreach (var track in library)
            track.ManuallyAdded = manual?.Contains(track.Path) ??
                !saved.MusicFolders.Any(folder => InsideFolder(track.Path, folder));
        var known = library.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        // 收藏中可能有已从播放列表移除的歌曲。两边都存在时共享同一个曲目对象。
        var restored = await Task.Run(() =>
        {
            var result = new List<Track>();
            foreach (var key in saved.Likes.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (known.TryGetValue(key, out var track)) result.Add(track);
                else if (Path.IsPathFullyQualified(key)) result.Add(Track.Read(key, fallback, covers));
            }
            return result;
        });
        foreach (var t in restored) t.Liked = true;
        favorites.AddRange(restored);
        await RestorePlaylists(saved);
    }

    void Finish(object? sender, CancelEventArgs e)
    {
        if (!test && TryHideToTray()) { e.Cancel = true; return; }
        closed = true;
        StopWatchers();
        DisposeTray();
        pulse.Stop();
        CancelMove();
        visualClock.Stop();
        lyricReturn.Stop();
        notices.Stop();
        if (ready && !test) Save();
        player.Dispose();
    }
    void Save()
    {
        if (!ready) return;
        preferences.Files = library.Select(t => t.Path).ToList();
        preferences.ManualFiles = library.Where(t => t.ManuallyAdded).Select(t => t.Path).ToList();
        if (preferences.SkippedSongs.Count != 0)
        {
            var present = preferences.Files.ToHashSet(StringComparer.OrdinalIgnoreCase);
            preferences.SkippedSongs.RemoveAll(present.Contains);
        }
        preferences.Likes = favorites.Select(t => t.Key).ToList();
        preferences.QueueTab = queueTab;
        preferences.BrowseFolder = browseFolder;
        preferences.QueueFolder = queueFolder;
        preferences.FolderQueueQuery = folderQueueQuery;
        preferences.CustomPlaylist = customPlaylistName;
        preferences.QueuePlaylist = queuePlaylistName;
        preferences.Playlists = playlists.Select(p => new SavedPlaylist
        {
            Name = p.Name,
            Files = [.. p.Files]
        }).ToList();
        preferences.Volume = Volume.Value;
        preferences.Unmute = lastVolume;
        preferences.Mode = mode;
        preferences.Last = current?.Key;
        preferences.Offset = position;
        preferences.Tab = tab;
        try { preferences.Write(storage); }
        catch { Notice(Tr("SaveError")); }
    }

    async Task<List<Track>> LoadBatch(IEnumerable<string> inputs, bool restore)
    {
        var seen = library.Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retained = favorites.Union(customTracks).ToDictionary(t => t.Path, PathComparer);
        var list = new List<Track>();
        var first = await Task.Run(() => (restore ? inputs : Library.Expand(inputs))
            .Where(s => !string.IsNullOrWhiteSpace(s) && seen.Add(s)).ToArray());
        foreach (var paths in first.Chunk(40))
        {
            if (closed) break;
            var batch = await Task.Run(() => paths.Select(s =>
                retained.TryGetValue(s, out var favorite) ? favorite : Track.Read(s, fallback, covers)).ToList());
            if (!restore)
                foreach (var track in batch) track.ManuallyAdded = true;
            library.AddRange(batch);
            list.AddRange(batch);
            if (first.Length > 40)
            {
                Notice(Tr("LoadingCount", list.Count, first.Length));
                if (tab == 0) Refresh();
            }
        }
        return list;
    }

    async Task Import(string[] paths, bool play = false)
    {
        if (!ready || importing || changingCovers) { Notice(Tr("Loading")); return; }
        importing = true;
        try
        {
            var added = await LoadBatch(paths, false);
            if (closed) return;
            var match = added.FirstOrDefault() ?? library.FirstOrDefault(t => paths.Contains(t.Path, StringComparer.OrdinalIgnoreCase));
            Switch(0);
            if (match != null && (play || current == null || (!player.Playing && added.Contains(current))))
            {
                SetQueue(0, library);
                SelectSong(match, play);
            }
            else if (queueTab == 0 && queue.Count + added.Count == library.Count)
                queue.AddRange(added);
            Notice(added.Count == 0 ? Tr("NoNew") : Tr("Added", added.Count));
            Save();
        }
        catch { Notice(Tr("ReadError")); Refresh(); }
        finally { importing = false; }
    }

    void Switch(int index)
    {
        if (IsManaging) EndManagement();
        ShowDetails(false);
        tab = index;
        bool inLibrary = tab is 0 or FolderIndex;
        LibraryTab.IsChecked = inLibrary;
        AllSongsView.IsChecked = tab == 0;
        LikedTab.IsChecked = tab == 1;
        FoldersView.IsChecked = tab == FolderIndex;
        CustomTab.IsChecked = tab == CustomIndex;
        Search.Clear();
        Refresh();
        if (ready && current == null && visible.Count != 0)
        {
            SetQueue(tab, visible, browseFolder, Search.Text.Trim());
            SelectSong(visible[0], false);
        }
        if (AtFolderRoot || AtCustomRoot) return;
        if (current != null && visible.Contains(current)) Rows.ScrollIntoView(current);
        else if (visible.Count != 0) Rows.ScrollIntoView(visible[0]);
    }

    void Refresh()
    {
        if (heldTrack != null) CancelMove();
        var query = Search.Text.Trim();
        visible.Clear();
        FolderBack.Visibility = Visibility.Collapsed;
        Summary.ToolTip = null;
        if (tab == FolderIndex) ShowFolderView(query);
        else if (tab == CustomIndex) ShowCustomView(query);
        else visible.AddRange(Source(tab).Where(t => MatchesSong(t, query)));

        LibraryViews.Visibility = tab == 0 || AtFolderRoot ? Visibility.Visible : Visibility.Collapsed;
        FolderRows.Visibility = AtFolderRoot ? Visibility.Visible : Visibility.Collapsed;
        PlaylistRows.Visibility = AtCustomRoot ? Visibility.Visible : Visibility.Collapsed;
        Rows.Visibility = AtFolderRoot || AtCustomRoot ? Visibility.Collapsed : Visibility.Visible;
        Placeholder.Text = AtFolderRoot ? Tr("SearchFolder") : AtCustomRoot ? Tr("SearchList") : Tr("Search");
        if (!AtFolderRoot && !AtCustomRoot)
        {
            FolderRows.ItemsSource = null;
            PlaylistRows.ItemsSource = null;
            for (int i = 0; i < visible.Count; i++) visible[i].Number = i + 1;
            if (Rows.ItemsSource == null) Rows.ItemsSource = visible;
            else Rows.Items.Refresh();
        }
        else
        {
            Rows.ItemsSource = null;
            if (!AtFolderRoot) FolderRows.ItemsSource = null;
            if (!AtCustomRoot) PlaylistRows.ItemsSource = null;
        }

        if (tab != FolderIndex && tab != CustomIndex)
        {
            var total = TimeSpan.FromSeconds(visible.Sum(t => t.Seconds));
            Summary.Text = Tr("Tracks", visible.Count) + (total.TotalSeconds < 1 ? "" :
                "   ·   " + (total.TotalHours >= 1 ? Tr("Hours", (int)total.TotalHours) : "") + Tr("Minutes", total.Minutes, total.Seconds));
        }
        bool empty = AtCustomRoot ? PlaylistRows.Items.Count == 0 : visible.Count == 0;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = query.Length > 0 ? (AtFolderRoot ? Tr("NoFolders") : AtCustomRoot ? Tr("NoLists") : Tr("NoTracks")) : tab switch
        {
            1 => Tr("LikeHelp"),
            FolderIndex => preferences.MusicFolders.Count == 0
                ? Tr("ScanHelp")
                : scanning ? Tr("Scanning") : Tr("CheckFolders"),
            CustomIndex => playlists.Count == 0 ? Tr("NewHelp") : Tr("PlaylistEmpty"),
            _ => Tr("DropMusic")
        };
        EmptyAction.Visibility = tab == FolderIndex && query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyAction.Content = query.Length > 0 ? Tr("ClearSearch") : tab == 1 ? Tr("ViewLibrary") :
            AtCustomRoot ? Tr("CreateTitle") : Tr("AddMusic");
        UpdateManagementUi();
    }

    void SelectSong(Track t, bool play, double offset = 0)
    {
        player.Dispose();
        seeking = false;
        if (Seek.IsMouseCaptured) Seek.ReleaseMouseCapture();
        if (current != null) current.Current = false;
        current = t;
        if (InDetails) _ = LoadLyricsForCurrent();
        t.Current = true;
        ShowSongInfo(t);
        SetPosition(offset < t.Seconds ? offset : 0);
        if (!AtFolderRoot && visible.Contains(t)) Rows.ScrollIntoView(t);
        if (play) Resume();
        UpdateControls();
    }
    void ShowSongInfo(Track t)
    {
        _ = DisplayCover(t);
        InfoButton.Visibility = Visibility.Visible;
        BigLike.DataContext = t;
        BigLike.Visibility = Visibility.Visible;
        SongName.Text = t.Title;
        SongName.ToolTip = t.Title;
        Credits.Text = t.Credit;
        Credits.ToolTip = t.Credit;
        Quality.Text = t.Format;
        Title = t.Title + " - μ";
    }
    int coverRequest;
    async Task DisplayCover(Track t)
    {
        int request = ++coverRequest;
        Cover.Background = new ImageBrush(t.Thumb) { Stretch = Stretch.UniformToFill };
        var full = await Task.Run(t.FullCover);
        if (request == coverRequest && current == t && full != null && !closed) Cover.Background = new ImageBrush(full) { Stretch = Stretch.UniformToFill };
    }
    void ClearSong()
    {
        player.Dispose();
        if (current != null) current.Current = false;
        current = null;
        ShowDetails(false);
        Title = "μ";
        Cover.Background = new ImageBrush(fallback);
        SongName.Text = "μ";
        Credits.Text = Tr("Welcome");
        Quality.Text = "";
        InfoButton.Visibility = Visibility.Hidden;
        Credits.ToolTip = SongName.ToolTip = null;
        BigLike.Visibility = Visibility.Collapsed;
        SetPosition(0);
        UpdateControls();
    }
    void Resume()
    {
        if (current == null) return;
        try
        {
            if (!player.Loaded)
            {
                player.Open(current.Path, position);
                if (player.Duration > 0) current.Seconds = player.Duration;
                current.Notify(nameof(Track.Duration));
                SetPosition(position);
            }
            player.Play();
        }
        catch
        {
            player.Dispose();
            Notice(File.Exists(current.Path) ? Tr("PlayError") : Tr("MissingTrack"));
        }
        UpdateControls();
    }
    void UpdateControls()
    {
        PlaySymbol.Data = (Geometry)FindResource(player.Playing ? "PauseIcon" : "PlayIcon");
        UpdateSpectrum();
        Toggle.ToolTip = player.Playing ? Tr("PauseHint") : Tr("PlayHint");
    }
    void SetPosition(double value)
    {
        updating = true;
        double end = current?.Seconds ?? 0;
        Seek.IsEnabled = end > 0;
        Seek.Maximum = Math.Max(.1, end);
        Seek.Value = position = Math.Clamp(value, 0, end);
        Elapsed.Text = Track.Clock(position);
        if (InDetails) SyncLyrics();
        LengthText.Text = Track.Clock(end);
        updating = false;
    }
    void StartQueue(Track t)
    {
        SetQueue(tab, visible, browseFolder, Search.Text.Trim());
        SelectSong(t, true);
    }
    void PlayRow(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Track t })
        {
            if (IsManaging) { t.Selected = !t.Selected; UpdateManagementUi(); }
            else StartQueue(t);
        }
    }
    void PlayList(object? sender, RoutedEventArgs e)
    {
        if (visible.Count > 0) StartQueue(visible[0]);
        else Notice(Tr("NoPlayable"));
    }
    void PlayPause(object? sender, RoutedEventArgs e)
    {
        if (current == null) { PlayList(sender, e); return; }
        if (player.Playing) { player.Pause(); UpdateControls(); }
        else Resume();
    }
    void Advance(int step, bool natural = false)
    {
        if (queue.Count == 0)
        {
            if (visible.Count > 0) StartQueue(visible[0]);
            else { UpdateControls(); Notice(Tr("AddFirst")); }
            return;
        }
        int index = current == null ? -1 : queue.IndexOf(current);
        if (natural && mode == 0 && index == queue.Count - 1)
        {
            SetPosition(0);
            UpdateControls();
            return;
        }
        if (mode == 3 && queue.Count > 1)
        {
            if (step < 0 && history.TryPop(out var last) && queue.Contains(last)) { SelectSong(last, true); return; }
            if (current != null && step > 0) history.Push(current);
            index = (index + Random.Shared.Next(1, queue.Count)) % queue.Count;
        }
        else if (!(natural && mode == 2)) index = (index + step + queue.Count) % queue.Count;
        SelectSong(queue[Math.Max(0, index)], true);
    }
    void Next(object? sender, RoutedEventArgs e) => Advance(1);
    void Previous(object? sender, RoutedEventArgs e) => Advance(-1);
    void PaintMode()
    {
        Mode.ToolTip = Tr(modes[mode]) + Tr("ModeHint");
        ModeIcon.Data = Geometry.Parse(symbols[mode]);
    }
    void ChangeMode(object sender, RoutedEventArgs e)
    {
        mode = (mode + 1) % modes.Length;
        history.Clear();
        PaintMode();
        Notice(Tr(modes[mode]));
    }
}
