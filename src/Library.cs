using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace MuTing;

public sealed class Track : INotifyPropertyChanged
{
    public required string Path { get; init; }
    public string Title { get; private set; } = "";
    string? artistName;
    public string Artist => artistName ?? Tr("UnknownArtist");
    public string Album { get; private set; } = "";
    public string Credit => Artist + (Album.Length > 0 ? "  ·  " + Album : "");
    public string Hint => Title + "  —  " + Credit + Tr("TrackHint");
    public bool ManuallyAdded { get; set; }
    public string Key => Path;
    public double Seconds { get; set; }
    int bitrate;
    public string Format => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant()
        + (SampleRate > 0 ? Tr("RateDisplay", SampleRate / 1000.0) : "")
        + (bitrate > 0 ? Tr("BitrateDisplay", bitrate) : "");
    public int SampleRate { get; private set; }
    public bool Embedded { get; private set; }
    BitmapSource? OriginalThumb { get; set; }
    public TemporaryCover? Temporary { get; private set; }
    public BitmapSource? Thumb => Temporary?.Image ?? OriginalThumb;
    public void SetTemporary(TemporaryCover? cover)
    {
        Temporary = Embedded ? null : cover;
        Notify(nameof(Thumb));
    }
    internal void UpdateFrom(Track fresh)
    {
        Title = fresh.Title;
        artistName = fresh.artistName;
        Album = fresh.Album;
        bitrate = fresh.bitrate;
        SampleRate = fresh.SampleRate;
        Seconds = fresh.Seconds;
        Embedded = fresh.Embedded;
        OriginalThumb = fresh.OriginalThumb;
        Temporary = Embedded ? null : Temporary ?? fresh.Temporary;
        Notify(string.Empty);
    }
    public string Duration => Seconds > 0 ? Clock(Seconds) : "--:--";
    public static string Clock(double seconds) => seconds >= 3600
        ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss")
        : TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"mm\:ss");
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    bool liked, current;
    bool selected;
    int number;
    public bool Liked { get => liked; set { liked = value; Notify(); } }
    public bool Current { get => current; set { current = value; Notify(); } }
    public bool Selected { get => selected; set { selected = value; Notify(); } }
    public int Number { get => number; set { number = value; Notify(); } }

    static BitmapSource? Decode(Stream data, int size)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.StreamSource = data;
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = size;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch { return null; }
    }

    internal static BitmapSource? ReadImage(string path, int size)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Decode(file, size);
        }
        catch { return null; }
    }

    static BitmapSource? EmbeddedImage(TagLib.Tag? tag, int size)
    {
        try
        {
            var pictures = tag?.Pictures;
            var pic = pictures?.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? pictures?.FirstOrDefault();
            if (pic?.Data is { Count: > 0 and < 33554432 })
            {
                using var stream = new MemoryStream(pic.Data.Data);
                if (Decode(stream, size) is { } image) return image;
            }
        }
        catch { /* A damaged embedded cover can still have a folder fallback. */ }
        return null;
    }

    static BitmapSource? LocalImage(string path, int size)
    {
        var dir = System.IO.Path.GetDirectoryName(path)!;
        foreach (var name in new[] { System.IO.Path.GetFileNameWithoutExtension(path), "cover", "folder", "front", "封面" })
        foreach (var ext in new[] { ".jpg", ".png", ".jpeg" })
        {
            var file = System.IO.Path.Combine(dir, name + ext);
            if (!File.Exists(file)) continue;
            if (ReadImage(file, size) is { } image) return image;
        }
        return null;
    }

    public BitmapSource? FullCover()
    {
        if (Temporary is { } temp) return ReadImage(temp.Path, 900) ?? temp.Image;
        if (Embedded)
        {
            try
            {
                using var f = TagLib.File.Create(Path, TagLib.ReadStyle.None);
                return EmbeddedImage(f.Tag, 900) ?? OriginalThumb;
            }
            catch { return OriginalThumb; }
        }
        return LocalImage(Path, 900) ?? OriginalThumb;
    }

    public static Track Read(string path, BitmapSource placeholder, CoverPool? pool = null)
    {
        string title = System.IO.Path.GetFileNameWithoutExtension(path), album = "";
        string? artist = null;
        int bitrate = 0;
        double seconds = 0;
        int sampleRate = 0;
        BitmapSource? thumb = null;
        try
        {
            using var f = TagLib.File.Create(path);
            var t = f.Tag;
            if (!string.IsNullOrWhiteSpace(t.Title)) title = t.Title.Trim();
            if (!string.IsNullOrWhiteSpace(t.JoinedPerformers)) artist = t.JoinedPerformers;
            else if (!string.IsNullOrWhiteSpace(t.FirstAlbumArtist)) artist = t.FirstAlbumArtist;
            album = t.Album?.Trim() ?? "";
            var p = f.Properties;
            seconds = Math.Max(0, p.Duration.TotalSeconds);
            sampleRate = p.AudioSampleRate;
            bitrate = p.AudioBitrate;
            thumb = EmbeddedImage(t, 96);
        }
        catch { }
        return new Track { Path = path, Title = title, artistName = artist, Album = album,
            bitrate = bitrate, Seconds = seconds, SampleRate = sampleRate, Embedded = thumb != null,
            OriginalThumb = thumb ?? LocalImage(path, 96) ?? placeholder,
            Temporary = thumb == null ? pool?.Choose() : null };
    }
}

public sealed class SavedPlaylist
{
    public string Name { get; set; } = "";
    public List<string> Files { get; set; } = [];
}

public class Preferences
{
    public string Language { get; set; } = Locale.Default;
    public List<string> Files { get; set; } = [];
    public List<string> Likes { get; set; } = [];
    public Dictionary<string, string> Lyrics { get; set; } = new();
    public int Theme { get; set; }
    public string[] CustomColors { get; set; } = Scheme.CustomDefault.Fields;
    public string CoverDirectory { get; set; } = "";
    public bool BlurDetails { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public List<string> MusicFolders { get; set; } = [];
    public bool AutoScan { get; set; } = true;
    public bool FullScan { get; set; }
    // 旧版没有保存导入来源，null 与已记录但没有手动条目的空列表含义不同。
    public List<string>? ManualFiles { get; set; }
    public List<string> SkippedSongs { get; set; } = [];
    public List<SavedPlaylist> Playlists { get; set; } = [];
    public bool AutoReturnLyrics { get; set; } = true;
    public double LyricReturnSeconds { get; set; } = 3;
    public double Volume { get; set; } = 45;
    public double Unmute { get; set; } = 45;
    public int Mode { get; set; } = 1;
    public string? Last { get; set; }
    public int Tab { get; set; }
    public int? QueueTab { get; set; }
    public string? BrowseFolder { get; set; }
    public string? QueueFolder { get; set; }
    public string? FolderQueueQuery { get; set; }
    public string? CustomPlaylist { get; set; }
    public string? QueuePlaylist { get; set; }
    public double Offset { get; set; }

    public static string Location => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "μ", "播放记录.json");
    public static Preferences LoadWithLegacy(string path)
    {
        if (File.Exists(path)) return Load(path);
        var parent = Directory.GetParent(Path.GetDirectoryName(path)!)!;
        return Load(Path.Combine(parent.FullName, "暮听", "播放记录.json"));
    }
    public static Preferences Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) is { Files: not null, Likes: not null } prefs)
            {
                prefs.MusicFolders = (prefs.MusicFolders ?? []).Where(f => !string.IsNullOrWhiteSpace(f) && Path.IsPathFullyQualified(f))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                prefs.SkippedSongs ??= [];
                prefs.Playlists ??= [];
                prefs.Playlists = prefs.Playlists
                    .Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name))
                    .Select(p => new SavedPlaylist
                    {
                        Name = p.Name.Trim(),
                        Files = (p.Files ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    })
                    .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First()).ToList();
                // 1.0 只使用本地路径。旧版内置条目的相对键不能还原成用户歌曲。
                static bool IsLegacyKey(string? key) => key?.StartsWith("试听/", StringComparison.Ordinal) == true;
                prefs.Files.RemoveAll(IsLegacyKey);
                prefs.Likes.RemoveAll(IsLegacyKey);
                prefs.ManualFiles?.RemoveAll(IsLegacyKey);
                prefs.SkippedSongs.RemoveAll(IsLegacyKey);
                foreach (var list in prefs.Playlists) list.Files.RemoveAll(IsLegacyKey);
                prefs.Lyrics ??= new();
                foreach (var key in prefs.Lyrics.Keys.Where(IsLegacyKey).ToArray()) prefs.Lyrics.Remove(key);
                if (IsLegacyKey(prefs.Last)) { prefs.Last = null; prefs.Offset = 0; }
                if (prefs.Tab == 2) prefs.Tab = 0;
                if (prefs.QueueTab == 2) prefs.QueueTab = null;
                prefs.LyricReturnSeconds = Math.Clamp(prefs.LyricReturnSeconds, .5, 15);
                return prefs;
            }
        }
        catch { }
        return new();
    }
    public void Write(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        string temp = path + "." + Environment.ProcessId + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, path, true);
    }
}

public static class Library
{
    public const string Music = "*.mp3;*.flac;*.wav;*.m4a;*.aac;*.wma;*.aif;*.aiff";
    static readonly HashSet<string> Extensions = new(Music.Split(';').Select(s => s[1..]), StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> Expand(IEnumerable<string> paths)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        foreach (var input in paths)
        {
            if (Directory.Exists(input))
            {
                foreach (var f in Directory.EnumerateFiles(input, "*", options).Where(IsAudio).Order(StringComparer.OrdinalIgnoreCase))
                    yield return f;
            }
            else if (IsAudio(input)) yield return System.IO.Path.GetFullPath(input);
            else if (File.Exists(input) && System.IO.Path.GetExtension(input).ToLowerInvariant() is ".m3u" or ".m3u8")
            {
                var parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(input))!;
                string[] lines;
                try { lines = File.ReadAllLines(input, new UTF8Encoding(false, true)); }
                catch (DecoderFallbackException)
                {
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                    lines = File.ReadAllLines(input, Encoding.GetEncoding(936));
                }
                foreach (var line in lines)
                {
                    var item = line.Trim().Trim('"');
                    if (item.Length == 0 || item.StartsWith('#') || item.Contains("://") || item.StartsWith(@"\\") || item.StartsWith("//")) continue;
                    string file;
                    try { file = System.IO.Path.GetFullPath(item, parent); } catch { continue; }
                    if (IsAudio(file) && File.Exists(file)) yield return file;
                }
            }
        }
    }
    internal static bool IsAudio(string path) => Extensions.Contains(System.IO.Path.GetExtension(path));
}
