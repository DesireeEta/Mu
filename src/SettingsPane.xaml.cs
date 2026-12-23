using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MuTing;

public partial class SettingsPane : UserControl
{
    public Action? Cancelled;
    public Action<bool>? Commit;
    public List<string> Paths { get; } = [];
    bool busy;
    internal string PendingLanguage { get; private set; } = Locale.Default;
    void SelectLanguage(string code)
    {
        PendingLanguage = Locale.Normalize(code);
        LanguageName.Text = Locale.Names[PendingLanguage];
    }

    internal ContextMenu LanguageMenu()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = LanguageButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth = LanguageButton.ActualWidth
        };
        foreach (var (code, name) in Locale.Names)
        {
            var item = new MenuItem { Header = name, FontWeight = code == PendingLanguage ? FontWeights.Bold : FontWeights.Normal };
            item.Click += (_, _) => SelectLanguage(code);
            menu.Items.Add(item);
        }
        return menu;
    }

    void ChooseLanguage(object sender, RoutedEventArgs e) => LanguageMenu().IsOpen = true;

    internal void RefreshLanguage()
    {
        SelectLanguage(Locale.Current);
        ScanStatus.Text = "";
        Appearance.RefreshLanguage();
        DelayValue.Text = Tr("DelayDisplay", ReturnDelay.Value);
        RenderFolders();
    }

    public SettingsPane()
    {
        InitializeComponent();
        ReturnDelay.ValueChanged += (_, _) => DelayValue.Text = Tr("DelayDisplay", ReturnDelay.Value);
        Appearance.ValidityChanged += UpdateButtons;
        foreach (var tab in new[] { ScanTab, AppearanceTab, LyricsTab, TrayTab })
            tab.Checked += (_, _) => SettingsScroll.ScrollToTop();
    }

    public void Begin(Preferences prefs)
    {
        Paths.Clear();
        Paths.AddRange(prefs.MusicFolders);
        SelectLanguage(prefs.Language);
        RenderFolders();
        ScanTab.IsChecked = true;
        Automatic.IsChecked = prefs.AutoScan;
        Full.IsChecked = prefs.FullScan;
        Quick.IsChecked = !prefs.FullScan;
        Tray.IsChecked = prefs.CloseToTray;
        Appearance.Begin(prefs);
        LoadLyrics(prefs);
        SettingsScroll.ScrollToTop();
        Cancel.Focus();
    }

    public void Busy(bool value)
    {
        busy = value;
        UpdateButtons();
    }

    void UpdateButtons()
    {
        Apply.IsEnabled = !busy && Appearance.HasValidColor;
        ScanNow.IsEnabled = Apply.IsEnabled && Paths.Count > 0;
        RemoveMissing.IsEnabled = !busy;
        AppearanceTab.Content = Appearance.HasValidColor ? Tr("Appearance") : Tr("InvalidColor");
    }

    void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Tr("ChooseMusic"), Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) AddFolders(dialog.FolderNames);
    }

    internal void AddFolders(IEnumerable<string> folders)
    {
        foreach (string path in folders.Select(Path.TrimEndingDirectorySeparator))
            if (!Paths.Contains(path, StringComparer.OrdinalIgnoreCase)) Paths.Add(path);
        RenderFolders();
    }

    void RenderFolders()
    {
        Folders.Children.Clear();
        foreach (var path in Paths)
        {
            var row = new DockPanel { Height = 42 };
            var remove = new Button { Content = "×", FontSize = 18, ToolTip = Tr("StopScan") };
            remove.Click += (_, _) => { Paths.Remove(path); RenderFolders(); };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock { Text = path, ToolTip = path, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7,0,10,0), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 });
            Folders.Children.Add(row);
        }
        EmptyFolders.Visibility = Paths.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    void LoadLyrics(Preferences prefs)
    {
        AutoReturn.IsChecked = prefs.AutoReturnLyrics;
        ReturnDelay.Value = prefs.LyricReturnSeconds;
        DelayValue.Text = Tr("DelayDisplay", ReturnDelay.Value);
    }
    void ResetAppearance(object sender, RoutedEventArgs e) => Appearance.ResetTheme();
    void ResetLyrics(object sender, RoutedEventArgs e) => LoadLyrics(new Preferences());
    void CancelSettings(object sender, RoutedEventArgs e) => Cancelled?.Invoke();
    void SaveSettings(object sender, RoutedEventArgs e) => Commit?.Invoke(false);
    void StartScan(object sender, RoutedEventArgs e) => Commit?.Invoke(true);
}
