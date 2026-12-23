using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MuTing;

public partial class MainWindow
{
    // 保持已保存的文件夹和自定义列表编号不变。
    const int FolderIndex = 3;
    const int CustomIndex = 4;
    string? browseFolder, queueFolder;
    string folderQueueQuery = "";
    bool AtFolderRoot => tab == FolderIndex && browseFolder == null;

    public sealed record MusicFolder(string Directory, List<Track> Songs)
    {
        public string CountLabel => Locale.TrackCount(Songs.Count);
        public string Name => FolderName(Directory);
        public string Location
        {
            get
            {
                string parent = Path.GetDirectoryName(Directory) ?? Directory;
                return parent.Length > 42 ? "…" + parent[^41..] : parent;
            }
        }
    }

    static string FolderName(string directory) =>
        Path.GetFileName(directory) is { Length: > 0 } name ? name : directory;

    static bool MatchesSong(Track song, string query) => query.Length == 0 ||
        (song.Title + " " + song.Credit + " " + Path.GetFileName(song.Path))
            .Contains(query, StringComparison.OrdinalIgnoreCase);

    // 复用扫描已合并到播放列表的曲目。按完整目录区分同名文件夹，避免重复读取磁盘。
    IEnumerable<Track> InScanFolders() => library.Where(song =>
        preferences.MusicFolders.Any(root => InsideFolder(song.Path, root)));

    static IEnumerable<Track> DirectoryOrder(IEnumerable<Track> songs) =>
        songs.OrderBy(t => Path.GetDirectoryName(t.Path), PathComparer)
             .ThenBy(t => Path.GetFileName(t.Path), PathComparer);

    static bool MatchesFolder(Track song, string query) => MatchesSong(song, query) ||
        Path.GetDirectoryName(song.Path)!.Contains(query, StringComparison.OrdinalIgnoreCase);

    List<Track> FolderSongs(string? folder, string query = "") =>
        DirectoryOrder(InScanFolders().Where(t => (folder == null || PathComparer.Equals(
            Path.GetDirectoryName(t.Path), folder)) && MatchesFolder(t, query))).ToList();

    void ShowFolderView(string query)
    {
        FolderBackText.Text = Tr("AllFolders");
        if (browseFolder != null && !InScanFolders().Any(t => PathComparer.Equals(Path.GetDirectoryName(t.Path), browseFolder)))
            browseFolder = null;
        visible.AddRange(FolderSongs(browseFolder, query));
        if (AtFolderRoot)
        {
            var groups = visible.GroupBy(t => Path.GetDirectoryName(t.Path)!, PathComparer)
                .Select(group => new MusicFolder(group.Key, [.. group])).ToList();
            FolderRows.ItemsSource = groups;
            Summary.Text = Tr("FolderSummary", groups.Count, visible.Count);
        }
        else
        {
            Summary.Text = Tr("ListSummary", FolderName(browseFolder!), visible.Count);
            Summary.ToolTip = browseFolder;
            FolderBack.Visibility = Visibility.Visible;
        }
    }

    void OpenMusicFolder(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MusicFolder folder }) return;
        browseFolder = folder.Directory;
        Refresh();
        if (visible.Count != 0) Rows.ScrollIntoView(visible[0]);
    }

    void PlayMusicFolder(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MusicFolder folder } || folder.Songs.Count == 0) return;
        SetQueue(FolderIndex, folder.Songs, folder.Directory, Search.Text.Trim());
        SelectSong(folder.Songs[0], true);
    }

    void BackToFolders(object sender, RoutedEventArgs e)
    {
        if (tab == CustomIndex)
        {
            BackToCustomPlaylists(sender, e);
            return;
        }
        var previous = browseFolder;
        browseFolder = null;
        Refresh();
        var folder = FolderRows.Items.OfType<MusicFolder>().FirstOrDefault(f => PathComparer.Equals(f.Directory, previous));
        if (folder != null) FolderRows.ScrollIntoView(folder);
    }
}
