using System.IO;
using System.Windows.Threading;

namespace MuTing;

public partial class MainWindow
{
    bool scanning;
    readonly List<FileSystemWatcher> watchers = [];
    readonly DispatcherTimer scanDelay = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly CancellationTokenSource scanLifetime = new();
    static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    static bool InsideFolder(string file, string root)
    {
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    void StopWatchers()
    {
        scanDelay.Stop();
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
        if (closed) scanLifetime.Cancel();
    }

    void ConfigureWatchers()
    {
        StopWatchers();
        Settings.ScanStatus.Text = "";
        if (!preferences.AutoScan) return;
        foreach (var path in preferences.MusicFolders)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                watcher.Created += FolderChanged;
                watcher.Renamed += FolderChanged;
                watcher.Deleted += FolderChanged;
                watcher.Changed += FolderChanged;
                watcher.Error += (_, _) => QueueScan();
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                watcher?.Dispose();
            }
        }
    }

    void FolderChanged(object sender, FileSystemEventArgs e)
    {
        if (Library.IsAudio(e.FullPath) || e is RenamedEventArgs old && Library.IsAudio(old.OldFullPath) ||
            (e.ChangeType != WatcherChangeTypes.Changed && (Directory.Exists(e.FullPath) ||
            e.ChangeType == WatcherChangeTypes.Deleted && !Path.HasExtension(e.FullPath))))
            QueueScan();
    }

    void QueueScan()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (closed || !preferences.AutoScan) return;
            scanDelay.Stop();
            scanDelay.Start();
        });
    }

    async void RunPendingScan(object? sender, EventArgs e)
    {
        if (importing || changingCovers || heldTrack != null || Appearance.IsVisible) return;
        scanDelay.Stop();
        if (!closed && preferences.AutoScan) await ScanMusic(ScanAction.Automatic);
    }

    enum ScanAction { Automatic, ScanNow, RemoveMissing }

    // 无权限访问和临时离线的文件夹不能作为歌曲已删除的依据。
    static bool Missing(string path)
    {
        try { File.GetAttributes(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // 文件不存在与盘符、网络共享暂时不可用可能抛出相同异常。
            return Path.IsPathFullyQualified(path) && Directory.Exists(Path.GetPathRoot(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return false;
    }

    void ArrangeScannedSongs()
    {
        var slots = library.Select((track, index) => (track, index))
            .Where(x => preferences.MusicFolders.Any(root => InsideFolder(x.track.Path, root)))
            .ToArray();
        var sorted = slots.Select(x => x.track)
            .OrderBy(track => Path.GetDirectoryName(track.Path), PathComparer)
            .ThenBy(track => Path.GetFileName(track.Path), PathComparer)
            .ToArray();
        for (int i = 0; i < slots.Length; i++) library[slots[i].index] = sorted[i];
    }

    sealed record ScanResult(List<Track> Read, HashSet<string> Missing, int Unavailable);

    ScanResult ReadFolders(string[] folders, HashSet<string> known, bool full, string[] removalCandidates, CancellationToken token)
    {
        var found = new HashSet<string>(PathComparer);
        var available = new List<string>();
        foreach (string folder in folders)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (var file in Library.Expand([folder]))
                {
                    token.ThrowIfCancellationRequested();
                    if (full || !known.Contains(file)) found.Add(file);
                }
                available.Add(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        var tracks = new List<Track>();
        foreach (string path in found.Order(PathComparer))
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(path)) tracks.Add(Track.Read(path, fallback, covers));
        }
        var missing = new HashSet<string>(PathComparer);
        available.RemoveAll(folder => !Directory.Exists(folder));
        // 自动扫描的候选集合始终为空。手动完整扫描只清理可访问目录下由扫描导入的歌曲。
        foreach (var file in removalCandidates)
        {
            token.ThrowIfCancellationRequested();
            if (full && (found.Contains(file) || !available.Any(root => InsideFolder(file, root)))) continue;
            if (Missing(file)) missing.Add(file);
        }
        return new(tracks, missing, folders.Length - available.Count);
    }

    async Task ScanMusic(ScanAction action)
    {
        if (closed || importing || changingCovers) return;
        bool cleanupOnly = action == ScanAction.RemoveMissing;
        var folders = cleanupOnly ? [] : preferences.MusicFolders.ToArray();
        if (!cleanupOnly && folders.Length == 0) return;
        bool full = !cleanupOnly && preferences.FullScan;
        string[] removalCandidates = action switch
        {
            ScanAction.RemoveMissing => library.Where(t => t.ManuallyAdded).Select(t => t.Path).ToArray(),
            ScanAction.ScanNow when full => library.Where(t => !t.ManuallyAdded).Select(t => t.Path).ToArray(),
            _ => []
        };
        if (!cleanupOnly) scanDelay.Stop();
        scanning = importing = true;
        Settings.Busy(true);
        var known = cleanupOnly ? new HashSet<string>(PathComparer) : library.Select(t => t.Path).ToHashSet(PathComparer);
        if (!full && !cleanupOnly) known.UnionWith(preferences.SkippedSongs);
        Settings.ScanStatus.Text = cleanupOnly ? Tr("Checking") :
            full ? Tr("ScanningFull") : Tr("ScanningQuick");
        try
        {
            var result = await Task.Run(() => ReadFolders(folders, known, full, removalCandidates, scanLifetime.Token));
            if (closed) return;
            if (cleanupOnly && result.Missing.Count == 0)
            {
                Settings.ScanStatus.Text = removalCandidates.Length == 0 ? Tr("NoManual") :
                    Tr("CheckedOK", removalCandidates.Length);
                return;
            }

            // 在 UI 线程按路径合并，保留已有队列、拖动顺序以及收藏共用的曲目对象。
            var existing = AllTracks().ToDictionary(t => t.Path, PathComparer);
            var present = library.Select(t => t.Path).ToHashSet(PathComparer);
            bool wholeQueue = queueTab == 0 && queue.SequenceEqual(library);
            int added = 0, refreshed = 0;
            foreach (Track fresh in result.Read)
            {
                if (known.Contains(fresh.Path) && !present.Contains(fresh.Path)) continue;
                var song = fresh;
                if (existing.TryGetValue(fresh.Path, out var prior))
                {
                    song = prior;
                    if (full && fresh.Seconds > 0)
                    {
                        prior.UpdateFrom(fresh);
                        refreshed++;
                        if (prior == current)
                        {
                            ShowSongInfo(prior);
                            SetPosition(position);
                        }
                    }
                }
                if (!present.Add(song.Path)) continue;
                song.ManuallyAdded = false;
                library.Add(song);
                if (wholeQueue) queue.Add(song);
                added++;
            }
            if (result.Missing.Count > 0 && playlists.Count > 0)
            {
                var savedKeys = playlists.SelectMany(p => p.Files).ToHashSet(PathComparer);
                foreach (var track in library.Where(t => result.Missing.Contains(t.Path) && savedKeys.Contains(t.Key)))
                    if (!customTracks.Contains(track)) customTracks.Add(track);
            }
            int removed = library.RemoveAll(t => result.Missing.Contains(t.Path));
            if (queueTab == FolderIndex && added + removed + refreshed > 0)
            {
                var updated = FolderSongs(queueFolder, folderQueueQuery);
                if (current == null || updated.Contains(current) || result.Missing.Contains(current.Path))
                    queue = updated;
            }
            if (removed > 0 && queueTab is 0 or FolderIndex)
            {
                queue.RemoveAll(t => result.Missing.Contains(t.Path));
                history.Clear();
                if (current != null && result.Missing.Contains(current.Path) && !player.Playing)
                {
                    if (queue.Count == 0) ClearSong();
                    else SelectSong(queue[0], false);
                }
            }
            if (added > 0 && wholeQueue)
            {
                ArrangeScannedSongs();
                queue = [.. library];
            }
            if (added + removed + refreshed > 0)
            {
                Refresh();
                if (current == null && tab == 0 && library.Count != 0)
                {
                    SetQueue(0, library);
                    SelectSong(library[0], false);
                }
                Save();
            }
            string message = cleanupOnly ? Tr("Checked", removalCandidates.Length) :
                full ? Tr("FullResult", added, refreshed) : Tr("QuickResult", added);
            if (cleanupOnly || (full && action == ScanAction.ScanNow)) message += Tr("MissingRemoved", removed);
            if (result.Unavailable != 0) message += Tr("Unavailable", result.Unavailable);
            else if (preferences.AutoScan && watchers.Count < folders.Length) message += Tr("WatchError");
            Settings.ScanStatus.Text = message;
            if (!Settings.IsVisible && (action != ScanAction.Automatic || added + removed != 0 || result.Unavailable != 0)) Notice(message);
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Settings.ScanStatus.Text = Tr("ScanError");
            if (!Settings.IsVisible) Notice(Settings.ScanStatus.Text);
        }
        finally
        {
            scanning = importing = false;
            Settings.Busy(false);
            if (!closed && tab == FolderIndex && visible.Count == 0) Refresh();
        }
    }
}
