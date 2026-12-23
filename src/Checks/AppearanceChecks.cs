using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MuTing;
public partial class MainWindow
{
    async Task TestAppearance(bool restart)
    {
        var log = ".build/appearance.log";
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("未通过 " + name);
            File.AppendAllText(log, name + Environment.NewLine);
        }
        static Color ResourceColor(string name) => ((SolidColorBrush)Application.Current.FindResource(name)).Color;
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void PickLanguage(string label)
        {
            var menu = Settings.LanguageMenu();
            var items = menu.Items.Cast<MenuItem>().ToList();
            Check(items.Select(i => (string)i.Header).SequenceEqual(Locale.Names.Values), "语言菜单列出五种语言");
            items.Single(i => (string)i.Header == label).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        void OpenAppearanceTab()
        {
            Click(LogoButton);
            Settings.AppearanceTab.IsChecked = true;
        }
        if (restart)
        {
            Check(Locale.Current == "de" && Settings.Apply.Content as string == "Speichern" &&
                LibraryTab.Content as string == "Mediathek", "重启后恢复德语");
            Check(preferences.Theme == 5 && Scheme.Hex(ResourceColor("Accent")) == "#41DEAC", "重新打开后恢复自定义配色");
            Check(current?.Temporary != null && covers.Count > 0, "重新打开后使用已选封面文件夹");
            Check(!preferences.AutoReturnLyrics && preferences.LyricReturnSeconds == 6.5, "重启后保留歌词自动返回和延迟设置");
            Check(!preferences.BlurDetails, "重新打开后保留模糊背景开关");
            File.AppendAllText(log, "外观重启通过\n");
            return;
        }
        File.WriteAllText(log, "");
        await Import(TestFiles());
        Toast.Visibility = Visibility.Collapsed;
        var tracks = library.ToArray();
        await Task.Delay(420);
        Check(ReferenceEquals(AppMark.Source, Icon) &&
            Icon is BitmapFrame { PixelWidth: 256, PixelHeight: 256, Decoder.Frames.Count: 1 },
            "标题栏与窗口共用唯一的 256×256 图标");
        Click(LogoButton);
        Check(Settings.IsVisible && !Appearance.IsVisible && Settings.ScanTab.IsChecked == true, "软件图标只打开设置");
        Snapshot("settings");
        Settings.TrayTab.IsChecked = true;
        Snapshot("tray-settings");
        Settings.LyricsTab.IsChecked = true;
        await Task.Delay(180);
        Check(Settings.IsVisible && System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(LogoButton)
              && Settings.AutoReturn.IsVisible && Settings.AutoReturn.IsChecked == true &&
              Settings.ReturnDelay.Value == 3, "标题栏图标打开设置，默认 3 秒自动返回");
        Snapshot("lyric-settings");
        Settings.ReturnDelay.Value = 9;
        Click(Settings.Cancel);
        Check(preferences.LyricReturnSeconds == 3, "取消歌词设置保留原值");
        OpenAppearanceTab();
        await Task.Delay(180);
        Check(Settings.IsVisible && Appearance.IsVisible && Appearance.Themes.Children.Count == 6, "外观入口和五项预设及自定义");
        Snapshot("appearance");
        for (int i = 0; i < 5; i++)
        {
            Click((Button)((Border)Appearance.Themes.Children[i]).Child);
            await CommitSettings(false);
            await Task.Delay(60);
            Check(ResourceColor("Base") == Scheme.Parse(Scheme.Presets[i].Background) &&
                ((SolidColorBrush)SongName.Foreground).Color == ResourceColor("Ink"), "切换" + Scheme.Presets[i].Name);
            if (i < 2)
            {
                var tint = ResourceColor("Accent");
                Check(tint.B > tint.R && tint.B >= tint.G && ((SolidColorBrush)Toggle.Background).Color == tint,
                    "黑白主题播放按钮使用冷色强调色");
            }
            Snapshot("theme" + i);
            OpenAppearanceTab();
        }
        Appearance.HexBox.Text = "#123";
        Check(!Settings.Apply.IsEnabled, "拒绝无效色值");
        Settings.ScanTab.IsChecked = true;
        Check(!Settings.Apply.IsEnabled && !Settings.ScanNow.IsEnabled, "跨页保留无效色值提示并阻止保存");
        Settings.AppearanceTab.IsChecked = true;
        Appearance.HexBox.Text = "#41DEAC";
        Check(Appearance.Choice == 5 && Scheme.Hex(ResourceColor("Accent")) == "#41DEAC", "输入色值实时预览");
        Click(Settings.Cancel);
        Check(preferences.Theme == 4 && ResourceColor("Base") == Scheme.Parse(Scheme.Presets[4].Background), "取消恢复之前的主题");
        Click(InfoButton);
        for (int i=0;i<60 && !Information.CopyAll.IsEnabled;i++) await Task.Delay(50);
        var report = Information.Report;
        File.WriteAllText(".build/file-info.txt", report);
        Check(Information.IsVisible && report.Contains(tracks[0].Path) && report.Contains(Tr("Bitrate")) &&
            report.Contains(Tr("SampleRate")) && report.Contains(Tr("Pictures")) && report.Contains("600 × 600") && !report.Contains(Tr("ReadNote")), "格式区打开音频、文件和标签信息");
        Snapshot("file-info");
        Click(Information.ExitInfo);
        OpenAppearanceTab();
        Appearance.SelectTheme(1);
        await CommitSettings(false);
        Click(CoverButton);
        await Task.Delay(240);
        Check(InDetails && ArtLayer.IsVisible && ArtBlur.Background == Cover.Background, "详情页模糊背景跟随封面");
        Snapshot("light-detail");
        Click(Back);
        Check(!ArtLayer.IsVisible, "返回列表恢复主题背景");
        var dir = Path.GetFullPath(".build/随机封面样本");
        var sub = Path.Combine(dir, "子目录");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(dir,"破损.jpg"),"无效图片");
        for (int i=1;i<=2;i++)
        {
            using var output = File.Create(Path.Combine(sub, $"插画{i}.png"));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(tracks[i].FullCover()!));
            png.Save(output);
        }
        var pool = CoverPool.Scan(dir);
        Check(Enumerable.Range(0,64).Select(_ => pool.Choose()!.Path).Distinct().Count() == 2, "跳过损坏图片并随机选取子文件夹图片");
        var song = Path.GetFullPath(".build/没有内嵌封面的歌曲.wav");
        using (var wave = new NAudio.Wave.WaveFileWriter(song, new NAudio.Wave.WaveFormat(44100, 16, 2)))
            wave.Write(new byte[176400], 0, 176400);
        var before = File.ReadAllBytes(song);
        await Import([song]);
        var item = library.Single(t => t.Path == song);
        SelectSong(item, false);
        Check(item.Temporary == null && item.Thumb == fallback, "没有设置文件夹时保留默认插画");
        Width = MinWidth; Height = MinHeight;
        OpenAppearanceTab();
        Appearance.ChooseDirectory(dir);
        Appearance.SelectTheme(3);
        Appearance.Red.Value = 71;
        Appearance.HexBox.Text = "#41DEAC";
        await Task.Delay(150);
        Snapshot("custom-settings");
        await CommitSettings(false);
        await Task.Delay(200);
        Check(item.Temporary != null && item.Thumb == item.Temporary.Image && item.FullCover()!.PixelWidth > 96, "临时封面用于小图及主封面");
        Check(tracks.All(t => t.Embedded && t.Temporary == null), "原始内嵌封面优先");
        Toast.Visibility = Visibility.Collapsed;
        Snapshot("random-art");
        Click(CoverButton);
        await Task.Delay(200);
        Check(ArtBlur.Background == Cover.Background, "临时封面同步到模糊背景");
        OpenAppearanceTab();
        Appearance.Blur.IsChecked = false;
        Settings.LyricsTab.IsChecked = true;
        Settings.ReturnDelay.Value = 6.5;
        Settings.AutoReturn.IsChecked = false;
        Check(!Settings.ReturnDelay.IsEnabled, "关闭自动返回后禁用延迟调整");
        Click(Settings.Apply);
        Check(!preferences.BlurDetails && !preferences.AutoReturnLyrics && !Settings.IsVisible, "一次保存外观与歌词两个页面");
        OpenAppearanceTab();
        Appearance.ChooseDirectory("");
        await CommitSettings(false);
        Check(!ArtLayer.IsVisible && item.Temporary == null && item.Thumb == fallback, "关闭背景、清除封面目录后恢复默认");
        OpenAppearanceTab();
        Appearance.ChooseDirectory(dir);
        await CommitSettings(false);
        Check(File.ReadAllBytes(song).SequenceEqual(before), "未改写音频文件");
        Click(InfoButton);
        for (int i=0;i<60 && !Information.CopyAll.IsEnabled;i++) await Task.Delay(50);
        File.WriteAllText(".build/wav-info.txt", Information.Report);
        Check(Information.Report.Contains(Tr("Bits", 16)) && !Information.Report.Contains(Tr("ChannelMode")) && Information.Report.Contains(Tr("TempArt")), "无损歌曲位深与临时图片路径");
        Click(Information.ExitInfo);
        OpenSettings(this, new());
        PickLanguage("日本語");
        Click(Settings.Cancel);
        Check(Locale.Current == "en" && preferences.Language == "en", "取消未保存的语言选择");
        StartQueue(tracks[0]);
        await Task.Delay(420);
        var beforeSwitch = position;
        foreach (var (code, label) in Locale.Names)
        {
            OpenSettings(this, new());
            PickLanguage(label);
            Click(Settings.Apply);
            await Task.Delay(120);
            Check(Locale.Current == code && Settings.LanguageName.Text == label && Settings.Apply.Content as string == Tr("Save") &&
                LibraryTab.Content as string == Tr("Library") && Preferences.Load(storage).Language == code, label + " 保存与即时切换");
            Check(player.Playing && current == tracks[0] && current.Title == "音轨 01" && position >= beforeSwitch, label + " 切换保留播放状态与原始标签");
            OpenGuide();
            UpdateLayout();
            Check(shortcutHeading?.Text == Tr("Shortcuts") && GuideScroll.ScrollableHeight > 0, label + " 说明与快捷键");
            CloseOverlay();
            OpenInformation(tracks[0]);
            for (int i = 0; i < 60 && !Information.CopyAll.IsEnabled; i++) await Task.Delay(50);
            Check(Information.Report.Contains(Tr("Bitrate")) && Information.Report.Contains(Tr("SampleRate")) &&
                Information.Report.Contains(tracks[0].Title), label + " 文件信息与曲目原文");
            CloseOverlay();
        }
        SelectSong(item, false);
        Save();
        File.AppendAllText(log, "外观测试通过\n");
    }
}
