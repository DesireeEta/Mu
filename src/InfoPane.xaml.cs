using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace MuTing;

public record InfoLine(string Label, string? Value);
public partial class InfoPane : UserControl
{
    public Action? Close;
    int request;
    public string Report { get; private set; } = "";
    public InfoPane() => InitializeComponent();
    public async Task ShowTrack(Track t)
    {
        var version = ++request;
        DataContext = t;
        ExitInfo.Focus();
        Rows.Children.Clear();
        Scroller.ScrollToTop();
        CopyAll.IsEnabled = false;
        CopyState.Text = Tr("ReadingFile");
        Report = "";
        var lines = await Task.Run(() => Inspect(t));
        if (request != version) return;
        Report = string.Join(Environment.NewLine, lines.Select(l => l.Value == null ? "\n" + l.Label : l.Label + "　" + l.Value)).Trim();
        foreach (var entry in lines)
        {
            if (entry.Value == null)
            {
                var section = new TextBlock { Text = entry.Label, FontSize = 15, FontWeight = FontWeights.SemiBold,
                    Margin = new(0, Rows.Children.Count == 0 ? 0 : 16,0,5) };
                section.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                Rows.Children.Add(section);
                continue;
            }
            var row = new DockPanel { Margin = new(0,4,0,4) };
            var name = new TextBlock { Text = entry.Label, Width = 124, TextWrapping = TextWrapping.Wrap, Margin = new(0,0,12,0), FontSize = 13 };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            row.Children.Add(name);
            row.Children.Add(new TextBlock { Text = entry.Value, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            Rows.Children.Add(row);
        }
        CopyAll.IsEnabled = true;
        CopyState.Text = "";
    }
    static string PictureDetails(TagLib.IPicture picture)
    {
        string size = "";
        try
        {
            using var stream = new MemoryStream(picture.Data.Data, false);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            size = Tr("Pixels", frame.PixelWidth, frame.PixelHeight);
        }
        catch { }
        var type = picture.Type switch
        {
            TagLib.PictureType.FrontCover => Tr("FrontCover"), TagLib.PictureType.BackCover => Tr("BackCover"),
            TagLib.PictureType.Artist => Tr("Artist"), _ => Tr("Picture")
        };
        return Tr("PictureInfo", type, picture.MimeType, size, picture.Data.Count, picture.Description).Trim();
    }
    static List<InfoLine> Inspect(Track t)
    {
        var lines = new List<InfoLine>();
        void Section(string text) => lines.Add(new(text, null));
        void Field(string name, object? value)
        {
            if (value is null || value is uint and 0 || string.IsNullOrWhiteSpace(value.ToString())) return;
            lines.Add(new(name, value.ToString()!.Trim()));
        }
        static string Number(uint number, uint count) => count > 0 ? $"{number} / {count}" : number > 0 ? number.ToString() : "";
        static string Duration(double seconds) => TimeSpan.FromSeconds(Math.Max(0,seconds)).ToString(@"hh\:mm\:ss\.fff");
        static string Join(string[]? list) => list == null ? "" : string.Join(Locale.Current is "zh" or "ja" ? "、" : ", ", list.Where(s => !string.IsNullOrWhiteSpace(s)));
        Section(Tr("File"));
        Field(Tr("FileName"), Path.GetFileName(t.Path));
        Field(Tr("FullPath"), t.Path);
        try
        {
            var file = new FileInfo(t.Path);
            if (!file.Exists) { Field(Tr("Status"),Tr("NotFound")); return lines; }
            Field(Tr("FileSize"), Tr("SizeBytes", file.Length / 1048576d, file.Length));
            Field(Tr("Created"), file.CreationTime.ToString("yyyy-MM-dd HH:mm:ss"));
            Field(Tr("Modified"), file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
            Field(Tr("Attributes"), file.IsReadOnly ? Tr("ReadOnly") : Tr("Regular"));
            Section(Tr("AudioInfo"));
            using var audio = TagLib.File.Create(t.Path);
            var p = audio.Properties;
            var tag = audio.Tag;
            Field(Tr("FileFormat"), Path.GetExtension(t.Path).TrimStart('.').ToUpperInvariant());
            string codec = p.Description.Replace("Flac Audio",Tr("Flac"))
                .Replace("PCM Audio",Tr("Pcm")).Replace("AIFF Audio",Tr("Aiff"))
                .Replace("Microsoft WMA2 Audio",Tr("Wma")).Replace("MPEG-4 Audio",Tr("Mpeg4"))
                .Replace("MPEG Version 1 Audio, Layer 3",Tr("Mpeg1"))
                .Replace("MPEG Version 2 Audio, Layer 3",Tr("Mpeg2"));
            Field(Tr("Codec"), codec);
            Field(Tr("MediaType"), p.MediaTypes == TagLib.MediaTypes.Audio ? Tr("Audio") : p.MediaTypes.ToString());
            Field(Tr("Duration"), Duration(p.Duration.TotalSeconds > 0 ? p.Duration.TotalSeconds : t.Seconds));
            Field(Tr("SampleRate"), p.AudioSampleRate > 0 ? Tr("Hertz", p.AudioSampleRate) : Tr("NotProvided"));
            Field(Tr("Bitrate"), p.AudioBitrate > 0 ? Tr("Kbps", p.AudioBitrate) : Tr("NotProvided"));
            Field(Tr("Depth"), p.BitsPerSample > 0 ? Tr("Bits", p.BitsPerSample) : Tr("NotApplicable"));
            Field(Tr("Channels"), p.AudioChannels switch { 1 => Tr("Mono"), 2 => Tr("StereoTwo"), > 2 => Tr("ChannelCount", p.AudioChannels), _ => Tr("NotProvided") });
            if (p.Codecs.FirstOrDefault(c => c is TagLib.Mpeg.AudioHeader) is TagLib.Mpeg.AudioHeader mp3)
            {
                Field(Tr("ChannelMode"), mp3.ChannelMode switch
                {
                    TagLib.Mpeg.ChannelMode.JointStereo => Tr("Joint"),
                    TagLib.Mpeg.ChannelMode.DualChannel => Tr("Dual"),
                    TagLib.Mpeg.ChannelMode.SingleChannel => Tr("Mono"), _ => Tr("Stereo")
                });
                if (mp3.XingHeader.Present) Field(Tr("Frames"),mp3.XingHeader.TotalFrames);
                else if (mp3.VBRIHeader.Present) Field(Tr("Frames"),mp3.VBRIHeader.TotalFrames);
            }
            Field(Tr("TagFormat"), audio.TagTypesOnDisk == TagLib.TagTypes.None ? Tr("None") :
                audio.TagTypesOnDisk.ToString().Replace("Id3v","ID3v").Replace("FlacMetadata",Tr("FlacTags")).Replace("Xiph",Tr("Vorbis")));
            Section(Tr("TrackInfo"));
            Field(Tr("Title"),tag.Title ?? t.Title);
            Field(Tr("Subtitle"),tag.Subtitle);
            Field(Tr("Artist"),tag.JoinedPerformers);
            Field(Tr("Roles"),Join(tag.PerformersRole));
            Field(Tr("Album"),tag.Album);
            Field(Tr("AlbumArtist"),tag.JoinedAlbumArtists);
            Field(Tr("TrackNumber"), Number(tag.Track, tag.TrackCount));
            Field(Tr("DiscNumber"), Number(tag.Disc, tag.DiscCount));
            Field(Tr("Year"),tag.Year);
            Field(Tr("Genre"),tag.JoinedGenres);
            Field(Tr("Composer"),tag.JoinedComposers);
            Field(Tr("Conductor"),tag.Conductor);
            Field(Tr("Remix"),tag.RemixedBy);
            Field(Tr("Grouping"),tag.Grouping);
            Field(Tr("Bpm"),tag.BeatsPerMinute);
            Field(Tr("Key"),tag.InitialKey);
            Field(Tr("Publisher"),tag.Publisher);
            Field(Tr("Copyright"),tag.Copyright);
            Field(Tr("ISRC"),tag.ISRC);
            Field(Tr("Description"),tag.Description);
            Field(Tr("Comment"),tag.Comment);
            Field(Tr("TagDate"),tag.DateTagged?.ToString("yyyy-MM-dd HH:mm:ss"));
            Field(Tr("TitleSort"),tag.TitleSort);
            Field(Tr("AlbumSort"),tag.AlbumSort);
            Field(Tr("ArtistSort"),tag.JoinedPerformersSort);
            Field(Tr("AlbumArtistSort"),Join(tag.AlbumArtistsSort));
            Field(Tr("ComposerSort"),Join(tag.ComposersSort));
            foreach (var (name, gain, unit) in new[] {
                (Tr("TrackGain"), tag.ReplayGainTrackGain, Tr("Decibel")), (Tr("TrackPeak"), tag.ReplayGainTrackPeak, ""),
                (Tr("AlbumGain"), tag.ReplayGainAlbumGain, Tr("Decibel")), (Tr("AlbumPeak"), tag.ReplayGainAlbumPeak, "") })
                if (double.IsFinite(gain)) Field(name, gain.ToString("0.######", Locale.Culture) + unit);
            Field(Tr("MBTrack"),tag.MusicBrainzTrackId);
            Field(Tr("MBArtist"),tag.MusicBrainzArtistId);
            Field(Tr("MBRelease"),tag.MusicBrainzReleaseId);
            Field(Tr("MBGroup"),tag.MusicBrainzReleaseGroupId);
            Field(Tr("Country"),tag.MusicBrainzReleaseCountry);
            Field(Tr("ReleaseType"),tag.MusicBrainzReleaseType);
            Field(Tr("ReleaseStatus"),tag.MusicBrainzReleaseStatus);
            Field(Tr("DiscId"),tag.MusicBrainzDiscId);
            Field(Tr("ReleaseArtistId"),tag.MusicBrainzReleaseArtistId);
            Field(Tr("AmazonId"),tag.AmazonId);
            Field(Tr("Fingerprint"),tag.MusicIpId);
            Section(Tr("ArtLyrics"));
            Field(Tr("Pictures"), Tr("ImageCount", tag.Pictures.Length));
            int i = 0;
            foreach (var picture in tag.Pictures)
            {
                Field(Tr("ImageNumber", ++i), PictureDetails(picture));
            }
            if (t.Temporary is { } temp) Field(Tr("TempArt"), temp.Path);
            Field(Tr("EmbeddedLyrics"), string.IsNullOrWhiteSpace(tag.Lyrics) ? Tr("None") : tag.Lyrics);
            if (audio.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3)
                foreach (var frame in id3.GetFrames<TagLib.Id3v2.UserTextInformationFrame>())
                    Field(frame.Description, Join(frame.Text));
            if (audio.GetTag(TagLib.TagTypes.Xiph, false) is TagLib.Ogg.XiphComment xiph)
            {
                Section(Tr("RawTags"));
                foreach (var key in xiph)
                    if (!key.Contains("COVERART",StringComparison.OrdinalIgnoreCase) && !key.Contains("PICTURE",StringComparison.OrdinalIgnoreCase))
                        Field(key, Join(xiph.GetField(key)));
            }
        }
        catch { Field(Tr("ReadNote"), Tr("PartialInfo")); }
        return lines;
    }
    void Copy(string content)
    {
        try { Clipboard.SetText(content); CopyState.Text = Tr("Copied"); }
        catch { CopyState.Text = Tr("ClipboardBusy"); }
    }
    void CopyPath(object sender, RoutedEventArgs e) { if (DataContext is Track t) Copy(t.Path); }
    void CopyInfo(object sender, RoutedEventArgs e) => Copy(Report);
    void Done(object sender, RoutedEventArgs e) => Close?.Invoke();
}
