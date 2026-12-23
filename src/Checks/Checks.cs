using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MuTing;
public partial class MainWindow
{
    void Snapshot(string name)
    {
        UpdateLayout();
        var canvas = new RenderTargetBitmap((int)Math.Ceiling(Frame.ActualWidth), (int)Math.Ceiling(Frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        canvas.Render(Frame);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(canvas));
        using var stream = File.Create(".build/" + name + ".png");
        png.Save(stream);
    }
    static Button? FindRowButton(DependencyObject root, string name)
    {
        if (root is Button b && b.Name == name) return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindRowButton(VisualTreeHelper.GetChild(root, i), name) is { } found) return found;
        return null;
    }

    Button RowButton(Track t, string name)
    {
        Rows.ScrollIntoView(t);
        UpdateLayout();
        var item = Rows.ItemContainerGenerator.ContainerFromItem(t);
        return FindRowButton(item, name) ?? throw new Exception("歌曲行未找到 " + name);
    }

    async Task TestPlayer()
    {
        void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("未通过 " + message);
            File.AppendAllText(".build/checks.log", message + "\n");
        }
        if (Environment.GetCommandLineArgs().Contains("--layout-test"))
        {
            await TestWindowLayout();
            Close();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--scan-test") || Environment.GetCommandLineArgs().Contains("--scan-restore"))
        {
            await TestScan(Environment.GetCommandLineArgs().Contains("--scan-restore"));
            Quit();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--appearance-test") || Environment.GetCommandLineArgs().Contains("--appearance-restore"))
        {
            await TestAppearance(Environment.GetCommandLineArgs().Contains("--appearance-restore"));
            Close();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--order-test"))
        {
            Check(library.Select(t => t.Title).SequenceEqual(["音轨 03", "音轨 01", "音轨 02"]), "重启后播放列表顺序");
            Check(favorites.Select(t => t.Title).SequenceEqual(["音轨 02", "音轨 03", "音轨 01"]), "重启后收藏独立顺序");
            Check(queueTab == 1 && queue.SequenceEqual(favorites), "重启后播放队列使用收藏顺序");
            TitleButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(400);
            Check(InDetails && lyrics?.Label == "手动字幕.srt", "重启后记住手动加载的字幕");
            File.WriteAllText(".build/order.txt", "通过");
            Close();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--restore-test"))
        {
            Check(tab == 1 && library.Count == 0 && favorites.Count == 2, "重启后保留独立收藏");
            var item = favorites.Single(t => Path.GetFileName(t.Path) == "本地音乐.mp3");
            Check(visible.Contains(item) && item.Liked && current == item, "重启后恢复当前收藏曲目");
            StartQueue(item);
            await Task.Delay(600);
            Check(player.Playing && position > 0, "重启后从收藏直接播放已移除的歌曲");
            File.WriteAllText(".build/restart.txt", "通过");
            Close();
            return;
        }
        File.WriteAllText(".build/checks.log", "");
        await Task.Delay(600);
        Volume.Value = 45;
        Snapshot("main");
        Check(Title == "μ" && typeof(App).Assembly.GetName().Name == "μ" && tab == 0 && LibraryTab.IsChecked == true &&
            BrowseTabs.Children.Count == 3 && Empty.IsVisible && !Seek.IsEnabled && current == null && !player.Playing &&
            library.Count == 0 && favorites.Count == 0 && playlists.Count == 0, "首次启动空列表且未播放");
        Check(preferences.Theme == 0 && preferences.CoverDirectory == "" && preferences.BlurDetails && preferences.CloseToTray &&
            preferences.MusicFolders.Count == 0 && preferences.AutoScan && !preferences.FullScan && preferences.Lyrics.Count == 0 &&
            preferences.AutoReturnLyrics && preferences.LyricReturnSeconds == 3 && preferences.Volume == 45 && mode == 1, "默认设置无预置目录");
        Check(Locale.Current == "en" && preferences.Language == "en" && LibraryTab.Content as string == "Library"
            && Locale.Normalize(null) == "en" && Locale.Normalize("invalid") == "en", "首次启动及不支持的语言使用英语");
        var english = Locale.Read("en");
        foreach (var code in Locale.Names.Keys)
        {
            var strings = Locale.Read(code);
            Check(strings.Count == english.Count && english.All(entry =>
                strings.TryGetValue(entry.Key, out var value) && !string.IsNullOrWhiteSpace(value)
                && Arguments(value).SequenceEqual(Arguments(entry.Value))), code + " 翻译及占位符完整");
        }
        static IEnumerable<string> Arguments(string value) =>
            System.Text.RegularExpressions.Regex.Matches(value, @"\{\d+[^}]*\}").Select(m => m.Value).Order();
        new Preferences().Write(Path.GetFullPath(".build/默认设置.json"));
        using (var guide = new StreamReader(typeof(App).Assembly.GetManifestResourceStream("Guide.zh")!))
        {
            var text = guide.ReadToEnd();
            Check(text == File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "使用说明.txt")) &&
                text.StartsWith("μ 1.0") && text.Contains("移除失效歌曲") && !text.Contains("试听曲"), "内置说明与 1.0 随包说明一致");
        }
        OpenGuide();
        await Task.Delay(150);
        Check(Guide.IsVisible && GuideScroll.ScrollableHeight > 0 && shortcutHeading != null, "内置使用说明支持滚动");
        Snapshot("guide");
        Shortcuts.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(140);
        Check(GuideScroll.VerticalOffset > 0 && shortcutHeading!.TranslatePoint(new Point(), GuideScroll).Y is >= -1 and < 320,
            "跳至快捷键");
        CloseGuide(this, new());
        Check(!Overlay.IsVisible, "关闭使用说明");
        await Import(TestFiles());
        var tracks = library.ToArray();
        Toast.Visibility = Visibility.Collapsed;
        await Task.Delay(200);
        Check(Title.EndsWith(" - μ") && tracks.All(t => t.Artist == "音频测试"), "歌曲标题和艺术家");
        var legacyRoot = Path.GetFullPath(".build/旧记录验证");
        var legacy = Path.Combine(legacyRoot,"暮听","播放记录.json");
        var modern = Path.Combine(legacyRoot,"μ","播放记录.json");
        new Preferences { Files = ["旧歌曲"], Likes = ["旧歌曲"], Theme = 2 }.Write(legacy);
        var migrated = Preferences.LoadWithLegacy(Path.Combine(legacyRoot,"首次启动","播放记录.json"));
        Check(migrated.Files.SequenceEqual(["旧歌曲"]) && migrated.Likes.Contains("旧歌曲") && migrated.Theme == 2, "旧版歌单、收藏及外观兼容");
        new Preferences { Theme = 4 }.Write(modern);
        Check(Preferences.LoadWithLegacy(modern).Theme == 4 && Preferences.Load(legacy).Theme == 2, "优先读取 μ 设置且保留旧记录");
        const string oldKey = "试听/旧条目.mp3";
        new Preferences { Tab = 2, QueueTab = 2, Last = oldKey, Likes = [tracks[0].Path, oldKey],
            Playlists = [new() { Name = "旧列表", Files = [oldKey, tracks[1].Path] }], Lyrics = { [oldKey] = "旧歌词" } }.Write(modern);
        var upgraded = Preferences.Load(modern);
        Check(upgraded.Tab == 0 && upgraded.QueueTab == null && upgraded.Last == null && upgraded.Lyrics.Count == 0 &&
            upgraded.Likes.SequenceEqual([tracks[0].Path]) && upgraded.Playlists.Single().Files.SequenceEqual([tracks[1].Path]),
            "旧版内置条目清理不影响用户收藏和列表");
        Volume.Value = 0;
        var row = (System.Windows.Controls.ListBoxItem)Rows.ItemContainerGenerator.ContainerFromIndex(0);
        Check(row.InputHitTest(new Point(122, 20)) is System.Windows.Controls.Border, "歌曲行点击区域");
        Check(Seek.IsEnabled && Seek.ActualWidth > 100, "进度条已启用");
        Check(tracks.Length == 6 && visible.Count == 6 && current!.Title == "音轨 01" && current.Seconds > 60, "读取中文标签和时长");
        Check(tracks.All(t => t.Thumb != fallback && t.FullCover() != null), "读取内嵌封面");
        Search.Text = "轨 06";
        Check(visible.Count == 1 && visible[0].Title == "音轨 06", "搜索");
        Switch(0);
        Like(BigLike, new());
        Switch(1);
        Check(visible.Count == 1 && visible[0].Liked, "收藏");
        Switch(0);
        Remove(library);
        Width = MinWidth; Height = MinHeight;
        await Task.Delay(250);
        Snapshot("empty");
        var dir = Path.GetFullPath(".build/导入验证");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "本地音乐.mp3");
        File.Copy(tracks[1].Path, path, true);
        File.WriteAllLines(Path.Combine(dir, "曲目.m3u8"), ["#EXTM3U","本地音乐.mp3"]);
        await Import([dir, Path.Combine(dir, "曲目.m3u8")]);
        Check(library.Count == 1 && current!.Path == path, "文件夹和相对路径歌单去重");
        var local = library.Single();
        Like(BigLike, new());
        Check(local.Liked && favorites.Contains(local), "本地歌曲加入收藏");
        Toast.Visibility = Visibility.Collapsed;
        await Task.Delay(150);
        Snapshot("playlist");
        void RemoveByButton(Track track)
        {
            var button = RowButton(track, "RemoveButton");
            Check(button.Visibility == Visibility.Visible && button.ActualWidth > 0 &&
                (button.ToolTip as string)?.Equals(Tr(tab == 0 ? "RemoveKeepLiked" : "UnlikeKeep")) == true, "当前列表的单曲移除按钮");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        RemoveByButton(local);
        Check(library.Count == 0 && File.Exists(path) && favorites.Contains(local), "单首移除保留收藏和原文件");
        Switch(1);
        Check(visible.Contains(local) && RowButton(local, "RowLike").Visibility == Visibility.Collapsed, "收藏独立显示");
        StartQueue(local);
        Save();
        File.Copy(storage, Path.GetFullPath(".build/重启验证.json"), true);
        await Task.Delay(250);
        Toast.Visibility = Visibility.Collapsed;
        Snapshot("favorites");
        await Import([path]);
        Check(library.Single() == local && local.Liked && favorites.Count == 2, "重新导入保留爱心且不重复收藏");
        Remove(library);
        Check(library.Count == 0 && favorites.Contains(local) && player.Playing && current == local, "清空播放列表保留收藏且不打断收藏播放");
        Locate();
        Check(tab == 1 && visible.Contains(local), "定位仅收藏的歌曲");
        ReturnToPlaylist(local);
        Check(library.Single() == local, "加回播放列表");
        Switch(0);
        StartQueue(local);
        Switch(1);
        RemoveByButton(local);
        Check(library.Single() == local && !local.Liked && !favorites.Contains(local) && current == local && player.Playing, "移除收藏保留播放列表且不打断播放");
        var saved = Preferences.Load(storage);
        Check(saved.Files.Contains(path) && !saved.Likes.Contains(path), "取消收藏后独立保存两份列表");
        Switch(0);
        Remove(library);
        Check(library.Count == 0 && File.Exists(path), "移除后保留音乐文件");
        await Import(TestFiles());
        tracks = library.ToArray();
        await Task.Delay(250);
        Snapshot("small");
        var settings = new Preferences { Files = [path], Likes = [path], Offset = 3.25 };
        settings.Write(storage);
        Check(Preferences.Load(storage).Offset == 3.25 && Preferences.Load(storage).Likes.Contains(path), "保存和读取记录");
        Volume.Value = 33;
        Mute(null, new());
        Check(player.Volume == 0, "静音");
        Mute(null, new());
        Check(player.Volume == 33, "恢复音量");
        Volume.Value = 0;
        StartQueue(tracks[0]);
        await Task.Delay(900);
        Check(player.Playing && position > .2, "音频设备静音播放及进度更新 " + position);
        PlayPause(null, new());
        var a = position;
        await Task.Delay(400);
        Check(!player.Playing && position == a, "暂停");
        Jump(13);
        PlayPause(null, new());
        await Task.Delay(600);
        Check(position > 13 && position < 16, "跳转和恢复 " + position);
        Advance(1);
        await Task.Delay(280);
        Check(current == tracks[1] && player.Playing, "下一首");
        Advance(-1);
        Check(current == tracks[0], "上一首");
        Jump(current!.Seconds - .5);
        await Task.Delay(2100);
        Check(current == tracks[1] && player.Playing, "自然播完自动切歌");
        player.Dispose();
        var formats = Path.GetFullPath(".build/格式验证");
        if (Directory.Exists(formats))
        {
            string wave = Path.Combine(formats, "音乐.wav");
            using (var stream = new NAudio.Wave.WaveFileReader(wave))
            {
                try { NAudio.Wave.MediaFoundationEncoder.EncodeToAac(stream, Path.ChangeExtension(wave, ".m4a"), 128000); }
                catch (Exception ex) { File.AppendAllText(".build/checks.log", ex.Message + "\n"); }
            }
            using (var stream = new NAudio.Wave.WaveFileReader(wave))
            {
                try { NAudio.Wave.MediaFoundationEncoder.EncodeToWma(stream, Path.ChangeExtension(wave, ".wma"), 128000); }
                catch (Exception ex) { File.AppendAllText(".build/checks.log", ex.Message + "\n"); }
            }
            using (var coverFile = File.Create(Path.Combine(formats, "cover.jpg")))
            {
                var jpeg = new JpegBitmapEncoder();
                jpeg.Frames.Add(BitmapFrame.Create(fallback));
                jpeg.Save(coverFile);
            }
            Check(Track.Read(wave, fallback).FullCover() != null, "同目录 cover.jpg 封面");
            var samples = Library.Expand([formats]).ToArray();
            Check(new[] { ".aiff", ".flac", ".m4a", ".wav", ".wma" }.All(ext => samples.Any(f =>
                Path.GetExtension(f).Equals(ext, StringComparison.OrdinalIgnoreCase))), "五种扩展格式样本齐全");
            foreach (var file in samples)
            {
                try
                {
                    player.Open(file, 0);
                    player.Play();
                    await Task.Delay(400);
                    Check(player.Position > 0 && player.Duration > player.Position, file + "  " + player.Position + " / " + player.Duration);
                }
                finally { player.Dispose(); }
            }
        }
        mode = 2;
        StartQueue(tracks[3]);
        Advance(1, true);
        Check(current == tracks[3], "单曲循环");
        mode = 3;
        Advance(1);
        Check(current != tracks[3], "随机播放");
        Advance(-1);
        Check(current == tracks[3], "随机播放返回上一首");
        mode = 0;
        StartQueue(tracks[^1]);
        player.Dispose();
        Advance(1, true);
        Check(!player.Playing && position == 0, "顺序播放末尾停止");
        WindowState = WindowState.Normal;
        Width = 1050; Height = 664;
        for (int i = 0; i < 20 && (Math.Abs(Frame.ActualWidth - Width) > 2 || Math.Abs(Frame.ActualHeight - Height) > 2); i++)
            await Task.Delay(50);
        Check(Math.Abs(Frame.ActualWidth - 1050) <= 2 && Math.Abs(Frame.ActualHeight - 664) <= 2,
            $"恢复常规窗口尺寸 {Frame.ActualWidth:0}×{Frame.ActualHeight:0} ({WindowState})");
        Remove(library);
        var folder = Path.GetFullPath(".build/排序与歌词");
        Directory.CreateDirectory(folder);
        var files = Enumerable.Range(0, 3).Select(i => Path.Combine(folder, i == 1 ? "其他.mp3" : $"歌曲{i}.mp3")).ToArray();
        for (int i = 0; i < 3; i++) File.Copy(tracks[i].Path, files[i], true);
        var auto = Path.ChangeExtension(files[0], ".lrc");
        File.WriteAllText(auto, "[00:00.00]码头的灯一盏一盏亮起\n[00:04.20]风吹过空荡的长椅\n[00:09.00]远处的山，慢慢沉进暮色\n[00:12.00]我把落日装进船舱\n[00:18.00]沿着水面的金光去远航\n[00:23.00]回头望，来时的岸\n[00:28.00]像一封没寄出的信");
        var sub = Path.Combine(folder, "手动字幕.srt");
        File.WriteAllText(sub, "1\n00:00:00,000 --> 00:00:02,500\n第一行\n\n2\n00:00:04,000 --> 00:00:09,000\n第二行");
        await Import(files);
        foreach (var t in favorites.ToArray()) ToggleFavorite(t);
        foreach (var t in library) ToggleFavorite(t);
        var a0 = library[0]; var b0 = library[1]; var c0 = library[2];
        StartQueue(a0);
        Toast.Visibility = Visibility.Collapsed;
        await Task.Delay(420);
        void SimulateMove(Track track, int target)
        {
            UpdateLayout();
            var button = RowButton(track, "SongButton");
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
            Check(heldTrack == track && Lists.IsMouseCaptured, "歌曲行按下并捕获拖动");
            pressedAt = new Point(105, (visible.IndexOf(track) + .5) * rowHeight);
            var point = new Point(105, Math.Max(1, target * rowHeight - 2));
            UpdateMove(point);
            Check(dragging && DropLine.IsVisible && Slot(point.Y) == target, "拖动目标位置和插入线");
            FinishMove(point);
        }
        SimulateMove(c0, 0);
        Check(library.SequenceEqual([c0, a0, b0]) && favorites.SequenceEqual([a0, b0, c0]), "向上拖动只修改播放列表");
        Check(queue.SequenceEqual(library) && player.Playing && current == a0, "重排后保持播放和新队列");
        Snapshot("ordered");
        Search.Text = "歌曲";
        SimulateMove(a0, 0);
        Check(visible.Count == 2 && library[2] == b0, "搜索未匹配的歌曲保持原位");
        SimulateMove(c0, 0);
        Search.Clear();
        Check(library.SequenceEqual([c0, a0, b0]), "搜索时调整顺序");
        Switch(1);
        SimulateMove(a0, 3);
        Check(favorites.SequenceEqual([b0, c0, a0]) && queue.SequenceEqual(library), "向下拖动收藏不改变播放列表队列");
        StartQueue(b0);
        Advance(1);
        Check(current == c0, "按新收藏顺序切歌");
        Advance(1);
        Check(current == a0, "按新收藏顺序继续播放");
        CoverButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(550);
        Check(InDetails && lyrics?.Label == "歌曲0.lrc" && highlighted == 0, "封面进入详情并加载同名歌词");
        Check(Spectrum.Peak > .1, "解码音频驱动实时频谱");
        Jump(13);
        await Task.Delay(640);
        Check(highlighted == 3, "拖动进度后同步高亮歌词");
        Snapshot("details");
        Wheel(240);
        await Task.Delay(360);
        Check(player.Playing && LyricCenter == 1 && highlighted == 3 && position > 13, "播放时滚动预览不打断音乐");
        Snapshot("preview-lyrics");
        FollowLyrics();
        PlayPause(null, new());
        Check(!visualClock.IsEnabled && Spectrum.Peak == 0, "暂停后频谱停止");
        await LoadLyricsForCurrent(sub);
        Check(lyrics?.At(2) == 0 && lyrics.At(2.5) == 0 && lyrics.At(3.999) == 0 &&
            lyrics.At(4) == 1 && lyrics.At(12) == 1, "字幕间隔和末句保持高亮");
        Jump(3.8);
        Check(highlighted == 0 && LyricsList.SelectedIndex == 0, "跳转到字幕空隙时保留上一句");
        var lrc = LyricsFile.Parse("[00:01.00]第一句\n[00:02.00]  \n[00:04.00]下一句\n[00:04.00]译文\n[00:05.00]", "同步歌词");
        Check(lrc.At(.98) == -1 && lrc.At(1) == 0 && lrc.At(2) == 0 && lrc.At(3.999) == 0 &&
            lrc.At(4) == 1 && lrc.At(8) == 1 && lrc.Lines[1].Text == "下一句\n译文", "空时间戳不打断高亮，同步译文同时切换");
        var web = LyricsFile.Parse("WEBVTT\n\n00:01.000 --> 00:02.000\n前句\n\n00:06.000 --> 00:07.000\n后句", "字幕");
        Check(web.At(5.999) == 0 && web.At(6) == 1 && web.At(20) == 1, "视频字幕高亮无缝衔接");
        await Task.Delay(100);
        var second = (ListBoxItem)LyricsList.ItemContainerGenerator.ContainerFromIndex(1);
        second.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        Check(highlighted == 1 && position == 4, "暂停时点击歌词跳转到对应位置");
        Check(LyricsFile.Parse("[offset:200]\n[00:01.20][00:03.20]重复","文本").At(3.05) == 1, "多时间戳与偏移");
        Check(LyricsFile.Parse("WEBVTT\n\n00:01.000 --> 00:03.000\n字幕","文本").At(1.5) == 0, "网络视频字幕");
        Check(!LyricsFile.Parse("首行\n第二行","文本").Timed, "纯文本");
        Save();
        File.Copy(storage, Path.GetFullPath(".build/排序验证.json"), true);
        await CheckLyricLayout(Check);
        Advance(-1);
        await Task.Delay(300);
        Check(lyrics == null && NoLyrics.IsVisible, "切歌清除上一首歌词");
        Width = MinWidth; Height = MinHeight;
        await Task.Delay(120);
        Snapshot("details-empty");
        Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!InDetails && Lists.IsVisible && player.Playing && !visualClock.IsEnabled, "返回列表时播放不中断");
        File.WriteAllText(".build/result.txt", "通过");
        Close();
    }
}
