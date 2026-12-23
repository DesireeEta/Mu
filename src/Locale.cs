global using static MuTing.Translations;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Markup;

namespace MuTing;

internal static class Translations
{
    public static string Tr(string key, params object[] values)
    {
        string text = Locale.Strings[key];
        return values.Length == 0 ? text : string.Format(Locale.Culture, text, values);
    }
}

internal static class Locale
{
    internal const string Default = "en";
    internal static readonly Dictionary<string, string> Names = new()
    {
        ["en"] = "English", ["zh"] = "简体中文", ["fr"] = "Français",
        ["ja"] = "日本語", ["de"] = "Deutsch"
    };
    internal static string Normalize(string? code) => code != null && Names.ContainsKey(code) ? code : Default;
    internal static string Current { get; private set; } = Default;
    internal static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");
    internal static IReadOnlyDictionary<string, string> Strings { get; private set; } = Read(Default);
    static ResourceDictionary? active;

    internal static Dictionary<string, string> Read(string code)
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("Locale." + code)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    internal static void Apply(string code)
    {
        Current = Normalize(code);
        Culture = CultureInfo.GetCultureInfo(Current switch
        {
            "zh" => "zh-CN", "fr" => "fr-FR", "ja" => "ja-JP", "de" => "de-DE", _ => "en-US"
        });
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        Strings = Read(Current);
        var resources = new ResourceDictionary();
        foreach (var (key, value) in Strings) resources["L." + key] = value;
        var merged = Application.Current.Resources.MergedDictionaries;
        if (active == null) merged.Add(resources);
        else merged[merged.IndexOf(active)] = resources;
        active = resources;
    }

    internal static string TrackCount(int count) => count == 1 ? Tr("OneTrack") : Tr("TrackCount", count);
}

public partial class MainWindow
{
    void ChangeLanguage(string code)
    {
        if (Locale.Current == code) return;
        Locale.Apply(code);
        Language = XmlLanguage.GetLanguage(Locale.Culture.Name);
        GuideText.Children.Clear();
        shortcutHeading = null;
        if (Settings.IsVisible) Settings.RefreshLanguage();
        Toast.Visibility = Visibility.Collapsed;
        DisposeTray();
        UpdateCloseHint();
        PaintMode();
        UpdateControls();
        Refresh();
        foreach (var track in AllTracks()) track.Notify(string.Empty);
        if (current == null) Credits.Text = Tr("Welcome");
        else
        {
            Credits.Text = current.Credit;
            Credits.ToolTip = current.Credit;
            Quality.Text = current.Format;
        }
        CoverButton.ToolTip = TitleButton.ToolTip = Tr(InDetails ? "Back" : "ShowDetails");
        LyricSource.Text = lyrics == null ? "" : Tr(lyrics.Timed ? "Synced" : "Plain");
        if (lyrics == null) LyricPrompt.Text = Tr("NoLyrics");
        else if (previewingLyrics && LyricCenter >= 0 && LyricCenter < lyrics.Lines.Count)
            ReturnToPlaying.Content = Tr("ReturnLine", Track.Clock(lyrics.Lines[LyricCenter].Start));
    }
}
