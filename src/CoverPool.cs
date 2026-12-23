using System.IO;
using System.Windows.Media.Imaging;

namespace MuTing;

public sealed record TemporaryCover(string Path, BitmapSource Image);

public sealed class CoverPool
{
    readonly List<string> paths = [];
    readonly Dictionary<string, TemporaryCover> cache = new(StringComparer.OrdinalIgnoreCase);
    readonly object gate = new();
    public int Count { get { lock(gate) return paths.Count; } }
    static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };

    public static CoverPool Scan(string directory)
    {
        var result = new CoverPool();
        if (string.IsNullOrWhiteSpace(directory)) return result;
        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true, RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
            };
            foreach (var file in Directory.EnumerateFiles(directory, "*", options))
                if (Extensions.Contains(Path.GetExtension(file))) result.paths.Add(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return result;
    }

    // 同一首歌在本次运行中复用同一张图，不写入标签或播放记录。
    public TemporaryCover? Choose()
    {
        lock (gate)
        {
            while (paths.Count > 0)
            {
                int i = Random.Shared.Next(paths.Count);
                var path = paths[i];
                if (cache.TryGetValue(path, out var prior)) return prior;
                if (Track.ReadImage(path, 96) is { } image)
                {
                    var result = new TemporaryCover(path, image);
                    if (cache.Count < 512) cache[path] = result;
                    return result;
                }
                paths[i] = paths[^1];
                paths.RemoveAt(paths.Count - 1);
            }
            return null;
        }
    }
}
