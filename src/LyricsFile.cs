using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Net;

namespace MuTing;
public record Cue(double Start, string Text);
public record LyricsFile(List<Cue> Lines, bool Timed, string Label)
{
    static readonly string[] Extensions = [".lrc", ".srt", ".vtt", ".txt"];
    static readonly Regex Lrc = new(@"\[(\d{1,5}):(\d{1,2})(?:[.:](\d{1,3}))?\]");
    static readonly Regex Range = new(@"^((?:\d{1,3}:)?\d{1,3}:\d\d[.,]\d{1,3})\s*-->\s*((?:\d{1,3}:)?\d{1,3}:\d\d[.,]\d{1,3})");
    public static bool Accepts(string file) => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);
    static double Seconds(string s)
    {
        double result = 0;
        foreach (var field in s.Replace(',', '.').Split(':'))
            result = result * 60 + double.Parse(field, CultureInfo.InvariantCulture);
        return result;
    }
    public static LyricsFile Parse(string text, string label)
    {
        if (text.Length > 2_000_000) throw new InvalidDataException();
        var lines = text.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        var cues = new List<Cue>();
        var plain = new List<Cue>();
        var offsetTag = Regex.Match(text, @"(?i)\[offset:\s*([+-]?\d{1,9})\s*\]");
        double offset = offsetTag.Success ? int.Parse(offsetTag.Groups[1].Value) / 1000.0 : 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            var range = Range.Match(line);
            if (range.Success)
            {
                var body = new List<string>();
                while (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[i + 1]) && !Range.IsMatch(lines[i + 1].Trim()))
                    body.Add(lines[++i].Trim());
                var caption = WebUtility.HtmlDecode(Regex.Replace(string.Join("\n", body), @"<[^>\r\n]{1,128}>", "")).Trim();
                if (caption.Length != 0)
                    cues.Add(new(Seconds(range.Groups[1].Value), caption));
                continue;
            }
            var stamps = Lrc.Matches(line);
            if (stamps.Count == 0)
            {
                if (!Regex.IsMatch(line, @"^\[[a-zA-Z]+:.*\]$")) plain.Add(new(-1, line));
                continue;
            }
            var words = Regex.Replace(Lrc.Replace(line, ""), @"<\d{1,4}:\d\d(?:\.\d{1,3})?>", "").Trim();
            if (words.Length == 0) continue;
            foreach (Match m in stamps)
            {
                var frac = m.Groups[3].Value;
                double time = int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) +
                    (frac.Length == 0 ? 0 : int.Parse(frac) / Math.Pow(10, frac.Length)) - offset;
                cues.Add(new(Math.Max(0, time), words));
            }
        }
        if (cues.Count == 0) return new(plain, false, label);
        var sorted = cues.GroupBy(c => c.Start).OrderBy(g => g.Key)
            .Select(g => new Cue(g.Key, string.Join("\n", g.Select(c => c.Text).Distinct()))).ToList();
        return new(sorted, true, label);
    }

    public static LyricsFile Read(string path)
    {
        if (new FileInfo(path).Length > 4_000_000) throw new InvalidDataException();
        string text;
        try { text = File.ReadAllText(path, new UTF8Encoding(false, true)); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            text = File.ReadAllText(path, Encoding.GetEncoding(54936));
        }
        return Parse(text, Path.GetFileName(path));
    }
    public static LyricsFile? Auto(Track track, string? preferred)
    {
        foreach (var path in new[] { preferred }.Concat(Extensions.Select(ext => Path.ChangeExtension(track.Path, ext))))
        {
            if (path == null || !File.Exists(path)) continue;
            try { if (Read(path) is { Lines.Count: > 0 } file) return file; } catch { }
        }
        try
        {
            using var audio = TagLib.File.Create(track.Path, TagLib.ReadStyle.None);
            if (!string.IsNullOrWhiteSpace(audio.Tag.Lyrics)) return Parse(audio.Tag.Lyrics, Tr("EmbeddedLyrics"));
        }
        catch { }
        return null;
    }
    public int At(double time)
    {
        if (!Timed) return -1;
        int start = 0, end = Lines.Count;
        while (start < end)
        {
            int mid = (start + end) / 2;
            if (Lines[mid].Start <= time) start = mid + 1;
            else end = mid;
        }
        // 只在下一句有效歌词开始时切换，忽略空时间戳和字幕之间的间隔。
        return start - 1;
    }
}
