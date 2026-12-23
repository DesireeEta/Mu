using System.Windows;
using System.Windows.Input;

namespace MuTing;
public partial class MainWindow
{
    AppearancePane Appearance => Settings.Appearance;
    CoverPool covers = new();
    bool changingCovers;
    bool lightTheme;
    IInputElement? priorFocus;

    void ConfigurePanels()
    {
        Settings.Cancelled = CloseOverlay;
        Settings.Commit = scan => _ = CommitSettings(scan);
        Settings.RemoveMissing.Click += async (_, _) => await ScanMusic(ScanAction.RemoveMissing);
        UpdateCloseHint();
        Appearance.Preview = ApplyPalette;
        Information.Close = CloseOverlay;
        ApplyPalette(AppearancePane.Saved(preferences), preferences.BlurDetails);
    }
    bool ApplyPalette(Scheme scheme, bool blur)
    {
        var (accent, adjusted, light) = scheme.Apply();
        lightTheme = light;
        Spectrum.SetTint(accent);
        ShowBackdrop(blur);
        return adjusted;
    }
    void ShowBackdrop(bool enabled)
    {
        bool use = InDetails && enabled;
        ArtLayer.Visibility = use ? Visibility.Visible : Visibility.Collapsed;
        ArtBlur.Opacity = lightTheme ? .52 : .70;
        ControlPanel.Opacity = use ? .78 : 1;
    }
    void OpenPanel(UIElement pane)
    {
        CancelMove();
        priorFocus = Keyboard.FocusedElement;
        DialogCard.Width = pane == Settings ? 664 : 598;
        pane.Visibility = Visibility.Visible;
        Overlay.Visibility = Visibility.Visible;
    }
    void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (!ready || changingCovers || (importing && !scanning)) { Notice(Tr("Loading")); return; }
        OpenPanel(Settings);
        Settings.Begin(preferences);
    }

    async Task CommitSettings(bool scanNow)
    {
        if (scanning || changingCovers || !Settings.IsVisible || !Appearance.HasValidColor) return;
        bool refreshCovers = preferences.CoverDirectory != Appearance.DirectoryPath ||
            (Appearance.DirectoryPath.Length > 0 && covers.Count == 0);
        preferences.Theme = Appearance.Choice;
        preferences.CustomColors = Appearance.Custom.Fields;
        preferences.BlurDetails = Appearance.Blurred;
        preferences.CoverDirectory = Appearance.DirectoryPath;
        bool changed = !preferences.MusicFolders.SequenceEqual(Settings.Paths, StringComparer.OrdinalIgnoreCase)
            || preferences.AutoScan != Settings.Automatic.IsChecked || preferences.FullScan != Settings.Full.IsChecked;
        preferences.MusicFolders = [.. Settings.Paths];
        preferences.AutoScan = Settings.Automatic.IsChecked == true;
        preferences.FullScan = Settings.Full.IsChecked == true;
        preferences.CloseToTray = Settings.Tray.IsChecked == true;
        preferences.AutoReturnLyrics = Settings.AutoReturn.IsChecked == true;
        preferences.LyricReturnSeconds = Settings.ReturnDelay.Value;
        preferences.Language = Settings.PendingLanguage;
        ChangeLanguage(preferences.Language);
        ScheduleLyricReturn();
        UpdateCloseHint();
        Save();
        if (changed)
        {
            ConfigureWatchers();
            if (tab == FolderIndex) Refresh();
        }
        if (!scanNow) CloseOverlay();
        if (refreshCovers)
        {
            Settings.Busy(true);
            try { await RefreshCovers(); }
            finally { Settings.Busy(false); }
        }
        if (scanNow) await ScanMusic(ScanAction.ScanNow);
        else if (changed && preferences.AutoScan) await ScanMusic(ScanAction.Automatic);
    }

    void DismissOverlay(object sender, MouseButtonEventArgs e) { CloseOverlay(); e.Handled = true; }
    void CloseOverlay()
    {
        if (Settings.Visibility == Visibility.Visible)
            ApplyPalette(AppearancePane.Saved(preferences), preferences.BlurDetails);
        Overlay.Visibility = Visibility.Collapsed;
        Settings.Visibility = Information.Visibility = Guide.Visibility = Visibility.Collapsed;
        if (priorFocus is UIElement { IsVisible: true } target) target.Focus();
        else Keyboard.ClearFocus();
    }
    async Task RefreshCovers()
    {
        changingCovers = true;
        try
        {
            var directory = preferences.CoverDirectory;
            var pool = await Task.Run(() => CoverPool.Scan(directory));
            covers = pool;
            var tracks = AllTracks().Where(t => !t.Embedded)
                .OrderByDescending(t => t == current).ToArray();
            foreach (var batch in tracks.Chunk(24))
            {
                var choices = await Task.Run(() => batch.Select(_ => pool.Choose()).ToList());
                if (closed) return;
                for (int i = 0; i < batch.Length; i++)
                {
                    batch[i].SetTemporary(choices[i]);
                    if (batch[i] == current) _ = DisplayCover(batch[i]);
                }
            }
            if (directory.Length > 0 && pool.Count == 0) Notice(Tr("NoImages"));
            else Notice(directory.Length == 0 ? Tr("RandomOff") : Tr("CoversChanged"));
        }
        finally { changingCovers = false; }
    }

    void CurrentInfo(object sender, RoutedEventArgs e)
    {
        if (current != null) OpenInformation(current);
    }
    void OpenInformation(Track track)
    {
        OpenPanel(Information);
        _ = Information.ShowTrack(track);
    }
}
