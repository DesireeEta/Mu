using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MuTing;

public partial class MainWindow
{
    // 以实际布局为准。按钮内部的文字、图标和滑块模板属于同一个操作区域。
    static IEnumerable<FrameworkElement> LayoutTargets(DependencyObject root)
    {
        if (root is UIElement { IsVisible: false } or ScrollBar or RepeatButton) yield break;
        if (root is ButtonBase or TextBox or Slider ||
            root is FrameworkElement { Name: "SelectedSummary" or "Summary" or "LyricSource" or
                "Elapsed" or "LengthText" or "VolumeText" or "Hint" or "ScanStatus" or "Folder" or
                "IndexLabel" or "NowIcon" or "Handle" })
        {
            yield return (FrameworkElement)root;
            yield break;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var target in LayoutTargets(VisualTreeHelper.GetChild(root, i)))
                yield return target;
    }

    async Task TestWindowLayout()
    {
        const string log = ".build/layout.log";
        File.WriteAllText(log, "");
        int cases = 0;
        void Inspect(string state, string? snapshot = null)
        {
            UpdateLayout();
            string label = $"{Locale.Current} {Frame.ActualWidth:0}×{Frame.ActualHeight:0} {state}";
            void Fail(string message)
            {
                Snapshot("layout-failure");
                throw new Exception($"{label} {message}");
            }
            var bounds = new Rect(Frame.RenderSize);
            if (Overlay.IsVisible)
            {
                var card = DialogCard.TransformToAncestor(Frame).TransformBounds(new Rect(DialogCard.RenderSize));
                if (!bounds.Contains(card)) Fail("设置面板超出窗口");
                bounds = card;
            }
            bounds.Inflate(1, 1);
            var seen = new List<(Rect Box, string Name)>();
            foreach (var element in LayoutTargets(Overlay.IsVisible ? DialogCard : Frame))
            {
                // 列表容器会预生成视口外的行，独立检查第一行的操作按钮。
                if (ItemsControl.ContainerFromElement(Rows, element) != null ||
                    ItemsControl.ContainerFromElement(FolderRows, element) != null ||
                    ItemsControl.ContainerFromElement(PlaylistRows, element) != null) continue;
                if (element is TextBlock { Text.Length: 0 }) continue;
                var box = element.TransformToAncestor(Frame).TransformBounds(new Rect(element.RenderSize));
                string name = element.Name.Length > 0 ? element.Name : element.ToolTip?.ToString() ?? element.GetType().Name;
                if (box.Width <= 0 || box.Height <= 0 || !bounds.Contains(box)) Fail($"{name} 超出可用区域 {box}");
                foreach (var other in seen)
                {
                    var overlap = Rect.Intersect(box, other.Box);
                    if (overlap.Width > 1 && overlap.Height > 1) Fail($"{name} 与 {other.Name} 重叠 {overlap}");
                }
                seen.Add((box, name));
            }
            if (Lists.IsVisible && !Overlay.IsVisible)
            {
                var list = AtFolderRoot ? FolderRows : AtCustomRoot ? PlaylistRows : Rows;
                if (list.ActualHeight < 100 || (!IsManaging && Search.ActualWidth < 150)) Fail("列表或搜索框空间不足");
                if (tab == FolderIndex && browseFolder != null && (!FolderBack.IsVisible || LibraryViews.IsVisible))
                    Fail("文件夹内应仅显示返回入口");
                if (list.Items.Count > 0 && list.ItemContainerGenerator.ContainerFromIndex(0) == null)
                    Fail("首行未生成");
                if (list.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem row)
                {
                    var targets = LayoutTargets(row).ToList();
                    if (IsManaging && (targets.OfType<CheckBox>().Count() != 1 || targets.Count != 2))
                        Fail("多选行操作数量异常");
                    foreach (var button in targets.OfType<ButtonBase>())
                    {
                        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), row);
                        if (row.InputHitTest(center) is not DependencyObject hit || (hit != button && !button.IsAncestorOf(hit)))
                            Fail($"{button.Name} 中心被遮挡");
                    }
                }
            }
            if (snapshot != null) Snapshot("layout-" + Locale.Current + "-" + snapshot);
            File.AppendAllText(log, $"{label} · {seen.Count} 个区域通过\n");
            cases++;
        }

        var sizes = new[] { (888, 570), (888, 760), (1050, 664), (1280, 570), (1440, 900) };
        foreach (var code in Locale.Names.Keys)
        foreach (var (width, height) in sizes)
        {
            preferences.Language = code;
            ChangeLanguage(code);
            Width = width;
            Height = height;
            await Task.Delay(120);
            Inspect("首次启动空列表");
        }
        await Import(TestFiles());
        Toast.Visibility = Visibility.Collapsed;
        favorites.AddRange(library.Take(3));
        var folder = Path.GetDirectoryName(library[0].Path)!;
        preferences.MusicFolders = [folder];
        var playlist = new SavedPlaylist { Name = new string('长', 50), Files = library.Select(t => t.Key).ToList() };
        playlists.Add(playlist);
        foreach (var code in Locale.Names.Keys)
        foreach (var (width, height) in sizes)
        {
            preferences.Language = code;
            ChangeLanguage(code);
            Width = width;
            Height = height;
            await Task.Delay(120);
            bool small = width == 888 && height == 570;
            Switch(0);
            Inspect("播放列表", small ? "library" : null);
            Search.Text = new string('测', 100);
            Inspect("长搜索词与空结果");
            Search.Text = "音轨 01";
            Inspect("搜索结果");
            Search.Clear();
            BeginManagement();
            Inspect("管理未选择");
            SelectAllManaged(this, new());
            Inspect("管理全选", small ? "manage" : null);
            Switch(1);
            Inspect("我喜欢");
            BeginManagement();
            Inspect("收藏管理");
            EndManagement();
            OpenGuide();
            Inspect("使用说明", small ? "guide" : null);
            CloseOverlay();
            browseFolder = null;
            Switch(FolderIndex);
            Inspect("文件夹列表");
            browseFolder = folder;
            Refresh();
            Inspect("文件夹内", small ? "folder" : null);
            customPlaylistName = null;
            Switch(CustomIndex);
            Inspect("自定义列表", small ? "custom" : null);
            customPlaylistName = playlist.Name;
            Refresh();
            Inspect("长列表名", small ? "long-name" : null);
            BeginManagement();
            Inspect("自定义列表管理");
            EndManagement();
            ShowDetails(true, false);
            Inspect("播放详情", small ? "details" : null);
            ShowDetails(false);
            OpenSettings(this, new());
            Settings.Full.IsChecked = true;
            Settings.ScanStatus.Text = new string('测', 100);
            Inspect("音乐扫描与长状态", small ? "scan-cleanup" : null);
            Settings.AppearanceTab.IsChecked = true;
            Appearance.ChooseDirectory(new string('测', 150));
            Inspect("外观与长路径", small ? "appearance" : null);
            Appearance.HexBox.Text = "#12";
            Inspect("色值无效");
            Settings.LyricsTab.IsChecked = true;
            Inspect("歌词设置", small ? "lyrics" : null);
            Settings.TrayTab.IsChecked = true;
            Inspect("后台播放设置", small ? "tray" : null);
            CloseOverlay();
        }
        File.AppendAllText(log, $"共 {cases} 项\n布局检查通过\n");
        File.WriteAllText(".build/result.txt", "通过");
    }
}
