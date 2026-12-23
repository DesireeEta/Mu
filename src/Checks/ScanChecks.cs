using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace MuTing;

public partial class MainWindow
{
    async Task TestScan(bool restart)
    {
        const string log = ".build/scan.log";
        void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("未通过 " + message);
            File.AppendAllText(log, message + "\n");
        }
        static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        async Task ClickCleanup()
        {
            Check(Settings.RemoveMissing.IsEnabled, "手动清理按钮可用");
            Click(Settings.RemoveMissing);
            for (int i = 0; scanning && i < 100; i++) await Task.Delay(50);
            Check(!scanning && Settings.RemoveMissing.IsEnabled && Settings.IsVisible, "清理完成后留在设置页");
        }
        if (restart)
        {
            Check(preferences.AutoScan && !preferences.CloseToTray && preferences.MusicFolders.Count == 2,
                "重新打开后保留扫描目录和关闭方式");
            Check(library.Any(t => Path.GetFileName(t.Path) == "启动新增.mp3") && library.Count == 5, "启动自动补充新增歌曲");
            Check(favorites.Count == 1 && !library.Contains(favorites[0]), "启动快速扫描仍尊重手动移除");
            var retained = library.Single(t => Path.GetFileName(t.Path) == "重启前移走.mp3");
            Check(retained.ManuallyAdded && library.Count(t => !t.ManuallyAdded) == 3,
                "重启忽略旧版自动清理开关，保留失效条目和导入来源");
            Click(LogoButton);
            await CommitSettings(true);
            Check(library.Contains(retained), "保存并快速扫描不移除手动歌曲");
            await ClickCleanup();
            Check(library.Count == 4 && !library.Contains(retained), "点击后才移除扫描目录内的手动失效歌曲");
            Click(Settings.Cancel);
            Check(!TryHideToTray(), "关闭后台播放选项后不再隐藏到托盘");
            File.AppendAllText(log, "扫描重启通过\n");
            return;
        }

        File.WriteAllText(log, "");
        var samples = TestFiles();
        string root = Path.GetFullPath($".build/扫描测试-{Guid.NewGuid():N}");
        var music = Directory.CreateDirectory(Path.Combine(root, "本地音乐")).FullName;
        var album = Directory.CreateDirectory(Path.Combine(music, "专辑")).FullName;
        string one = Path.Combine(music, "第一首.mp3"), two = Path.Combine(album, "第二首.mp3");
        string outside = Path.Combine(root, "其他文件夹.mp3");
        File.Copy(samples[0], one);
        File.Copy(samples[1], two);
        File.Copy(samples[2], outside);
        await Import([outside]);
        var missingFile = Path.Combine(root, "手动添加.mp3");
        var movedFile = Path.Combine(root, "文件已移走.mp3");
        File.Copy(samples[0], missingFile);
        await Import([missingFile]);
        var manual = library.Single(t => t.Path == missingFile);
        ToggleFavorite(manual);
        var custom = new SavedPlaylist { Name = "保留的列表", Files = [manual.Key] };
        playlists.Add(custom);
        SelectSong(library[0], false);
        File.Move(missingFile, movedFile);
        Click(LogoButton);
        Check(!Settings.ScanNow.IsEnabled && library.Contains(manual), "未配置扫描目录时保留失效歌曲");
        Settings.Automatic.IsChecked = false;
        await CommitSettings(false);
        Check(library.Contains(manual) && !preferences.AutoScan, "保存设置不会同时执行清理");
        Click(LogoButton);
        Settings.Automatic.IsChecked = true;
        await ClickCleanup();
        Check(!preferences.AutoScan && Settings.Automatic.IsChecked == true, "独立清理不提交其他待保存设置");
        Check(library.Count == 1 && library[0].Path == outside && !queue.Contains(manual) &&
            manual.Liked && favorites.Contains(manual) && PlaylistSongs(custom).Contains(manual) &&
            File.Exists(movedFile) && Settings.ScanStatus.Text.Contains(Tr("MissingRemoved", 1)),
            "清理失效歌曲同步队列，保留原文件、收藏和自定义列表");
        Check(!Preferences.Load(storage).Files.Contains(missingFile), "清理结果已保存");
        Snapshot("scan-cleanup");
        ToggleFavorite(manual);
        playlists.Clear();
        customTracks.Clear();
        await ClickCleanup();
        Check(library.Count == 1 && Settings.ScanStatus.Text == Tr("CheckedOK", 1), "重复清理保留有效歌曲");
        Click(Settings.Cancel);
        var unused = Enumerable.Range('D', 23).Select(c => $"{(char)c}:\\")
            .FirstOrDefault(d => !Environment.GetLogicalDrives().Contains(d, PathComparer));
        if (unused != null)
            Check(!Missing(Path.Combine(unused, "离线.mp3")), "未连接的盘符不判定为文件丢失");
        Click(LogoButton);
        Settings.AddFolders([music, album, music]);
        Settings.Automatic.IsChecked = false;
        await CommitSettings(true);
        Check(library.Count == 3 && library[0].Path == outside && preferences.MusicFolders.Count == 2,
            "快速扫描子目录和重叠目录去重，保留原有歌曲");
        Check(LibraryViews.IsVisible && AllSongsView.IsChecked == true, "播放列表默认显示全部歌曲");
        Click(FoldersView);
        Check(LibraryTab.IsChecked == true && FoldersView.IsChecked == true && AtFolderRoot &&
            FolderRows.Items.Count == 2 && visible.Count == 2, "按文件夹浏览仅显示扫描目录内的歌曲");
        Click(AllSongsView);
        Check(AllSongsView.IsChecked == true && FoldersView.IsChecked == false && visible.Count == 3,
            "切回全部歌曲后保留手动导入的曲目");
        Track first = library.Single(t => t.Path == one);
        Track second = library.Single(t => t.Path == two);
        ToggleFavorite(first);
        Remove([first]);
        var lost = Track.Read(Path.Combine(album, "丢失.mp3"), fallback);
        library.Insert(1, lost);
        File.Copy(samples[3], two, true);
        await ScanMusic(ScanAction.ScanNow);
        Check(library.SequenceEqual([library[0], lost, second]) && second.Title == "音轨 02" &&
            !library.Contains(first) && first.Liked, "快速扫描仅新增，保留旧标签和缺失条目，跳过手动移除");
        Settings.Full.IsChecked = true;
        await CommitSettings(false);
        await ScanMusic(ScanAction.Automatic);
        Check(library.Contains(lost) && second.Title == "音轨 04", "自动完整扫描会更新标签但保留失效条目");
        Click(LogoButton);
        await ClickCleanup();
        Check(library.Contains(lost), "手动歌曲清理不移除扫描导入的歌曲");
        await CommitSettings(true);
        Check(library.Count == 3 && library[0].Path == outside && library[1] == second &&
            second.Title == "音轨 04" && library[2] == first && first.Liked && !library.Contains(lost),
            "完整扫描重读标签、清理缺失条目、恢复移除歌曲并保留收藏和顺序");
        Settings.Quick.IsChecked = true;
        Settings.Automatic.IsChecked = true;
        await CommitSettings(false);
        Remove([first]);
        var later = Path.Combine(album, "实时新增.mp3");
        File.Copy(samples[4], later);
        for (int i=0; i<90 && !library.Any(t => t.Path == later); i++) await Task.Delay(100);
        Check(library.Any(t => t.Path == later) && library.Count == 3 && !library.Contains(first), "运行中文件夹变化触发自动扫描");
        StartQueue(second);
        await Task.Delay(450);
        var before = position;
        Click(CloseButton);
        Check(trayImage is { Width: 256, Height: 256 }, "托盘使用 256×256 原图");
        await Task.Delay(550);
        Check(!IsVisible && trayIcon?.Visible == true && player.Playing && position > before, "关闭后隐藏到系统托盘并保持播放进度");
        trayMenu!.Items[2].PerformClick();
        Check(!player.Playing, "托盘暂停");
        trayMenu.Items[2].PerformClick();
        Check(player.Playing, "托盘继续播放");
        trayMenu.Items[0].PerformClick();
        await Task.Delay(160);
        Check(IsVisible && trayIcon?.Visible == false && player.Playing && current == second, "从托盘恢复原窗口且播放不中断");
        PlayPause(null, new());
        Click(LogoButton);
        Settings.Tray.IsChecked = false;
        await CommitSettings(false);
        StopWatchers();
        var beforeRestart = Path.Combine(music, "重启前移走.mp3");
        File.Copy(samples[0], beforeRestart);
        await Import([beforeRestart]);
        SelectSong(second, false);
        File.Move(beforeRestart, Path.Combine(root, "重启时已移走.mp3"));
        File.Copy(samples[5], Path.Combine(music, "启动新增.mp3"));
        Save();
        // 模拟从启用了自动清理的旧版升级。
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(storage))!;
        legacy["RemoveMissingSongs"] = true;
        File.WriteAllText(storage, legacy.ToJsonString());
        File.AppendAllText(log, "扫描和托盘通过\n");
    }
}
