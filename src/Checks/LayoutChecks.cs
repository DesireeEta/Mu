using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NAudio.Wave.SampleProviders;

namespace MuTing;

public partial class MainWindow
{
    void Wheel(int delta) => LyricsList.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
        { RoutedEvent = UIElement.PreviewMouseWheelEvent });

    async Task CheckLyricLayout(Action<bool, string> check)
    {
        string file = Path.GetFullPath(".build/歌词布局验证.lrc");
        var phrases = new List<string> { "[00:00.00]第一句", "[00:01.00]第二句", "[00:02.00]第三句",
            "[00:03.00]第四句", "[00:03.00]双语歌词的第二行" };
        for (int i = 4; i < 60; ++i) phrases.Add($"[00:{i:00}.00]第 {i + 1} 句");
        await File.WriteAllLinesAsync(file, phrases);
        Jump(0);
        await LoadLyricsForCurrent(file);
        await Task.Delay(120);

        ListBoxItem Row(int index) => (ListBoxItem)LyricsList.ItemContainerGenerator.ContainerFromIndex(index)
            ?? throw new InvalidOperationException($"未生成第 {index + 1} 行");
        double Displacement(int index)
        {
            var row = Row(index);
            return row.TranslatePoint(new Point(0, row.ActualHeight / 2), LyricsList).Y - LyricsList.ActualHeight / 2;
        }
        bool Centered(int index) => LyricsList.SelectedIndex == index && Math.Abs(Displacement(index)) < 1.2;
        check(Centered(0), "第一句居中");
        check(FrequencyLabels.IsVisible && FrequencyLabels.Children.Count == 11 &&
            FrequencyLabels.Children.Cast<TextBlock>().All(t => t.ActualWidth > 0 && t.ActualWidth >= t.DesiredSize.Width),
            "常规窗口完整显示十个频段的边界刻度");
        check(SpectrumView.Frequency(0) == 0 && SpectrumView.Frequency(10) == 24000 &&
            Enumerable.Range(1,9).All(i => SpectrumView.Frequency(i+1) == 2 * SpectrumView.Frequency(i)) &&
            ((TextBlock)FrequencyLabels.Children[0]).Text == "0 Hz" &&
            ((TextBlock)FrequencyLabels.Children[10]).Text == "24k", "十个频段从 0 至 24 kHz，正频率刻度按倍频程排列");
        Snapshot("first-line");

        double start = Displacement(2);
        Jump(1.2);
        UpdateLayout();
        await Task.Delay(85);
        double progress = Displacement(2);
        check(Centered(1), "切换过程中高亮句固定居中");
        await Task.Delay(330);
        double end = Displacement(2);
        check(start > progress + .5 && progress > end + .5, $"前后歌词平滑移动（{start:F1} → {progress:F1} → {end:F1}）");

        Jump(3.2);
        await Task.Delay(370);
        check(Centered(3) && Row(3).ActualHeight > Row(4).ActualHeight, "双行歌词整体居中");
        Snapshot("two-lines");
        double pausedAt = position;
        preferences.LyricReturnSeconds = .5;
        Wheel(-360);
        await Task.Delay(310);
        check(ReturnToPlaying.IsVisible && Math.Abs(Displacement(6)) < 1.2 && LyricsList.SelectedIndex == 3 &&
              position == pausedAt, "向后预览不改变播放位置和高亮");
        Wheel(120);
        await Task.Delay(310);
        check(lyricReturn.IsEnabled && Math.Abs(Displacement(5)) < 1.2, "向前预览并从最后一次滚动重新计时");
        SetPosition(4.2);
        check(LyricCenter == 5 && highlighted == 4, "播放进度变化不打断预览");
        await Task.Delay(320);
        check(!ReturnToPlaying.IsVisible && !lyricReturn.IsEnabled && Centered(4), "到时返回最新播放句");
        preferences.AutoReturnLyrics = false;
        Wheel(-12000);
        await Task.Delay(620);
        check(Math.Abs(Displacement(59)) < 1.2 && !lyricReturn.IsEnabled, "自动返回关闭后可停在最后一句");
        Wheel(12000);
        await Task.Delay(100);
        check(Math.Abs(Displacement(0)) < 1.2, "向前预览停在第一句");
        ReturnToPlaying.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        UpdateLayout();
        check(Centered(4) && !previewingLyrics, "手动恢复播放跟随");
        preferences.AutoReturnLyrics = true;
        preferences.LyricReturnSeconds = 3;
        Wheel(-120);
        Jump(42);
        await Task.Delay(60);
        Jump(7);
        await Task.Delay(60);
        Jump(59);
        await Task.Delay(360);
        check(Centered(59) && !previewingLyrics && !lyricReturn.IsEnabled, "跳转结束预览并居中最后一句");
        Snapshot("last-line");

        Width = MinWidth;
        await Task.Delay(180);
        check(Centered(59) && !FrequencyLabels.IsVisible && Spectrum.ActualHeight > 0, "窄窗口保持居中并隐藏刻度");
        Snapshot("narrow-lyrics");
        Width = 1050;
        Height = MinHeight;
        await Task.Delay(180);
        check(!FrequencyLabels.IsVisible && Spectrum.ActualHeight > 0, "矮窗口隐藏刻度但保留频谱");
        Height = 664;
        await Task.Delay(180);
        check(Centered(59) && FrequencyLabels.IsVisible, "放大窗口恢复刻度和居中");
        Jump(0);
        await Task.Delay(350);
        check(Centered(0), "跳回第一句居中");
        void Tone(int rate, int hz)
        {
            var input = new SpectrumInput(new SignalGenerator(rate, 1) { Frequency = hz, Gain = .08 });
            input.Read(new float[SpectrumInput.Size], 0, SpectrumInput.Size);
            Spectrum.DrawFrame(null);
            Spectrum.DrawFrame(input);
            double binHz = Math.Round((double)hz * SpectrumInput.Size / rate) * rate / SpectrumInput.Size;
            int bar = Spectrum.Levels.IndexOf(Spectrum.Peak);
            check(Spectrum.Peak > .5 && SpectrumView.Frequency(bar / 6.0) <= binHz &&
                SpectrumView.Frequency((bar + 1) / 6.0) >= binHz, $"{rate} Hz 采样下 {hz} Hz 信号落在正确频段");
        }
        Tone(48000, 100);
        Tone(48000, 1100);
        Tone(48000, 23900);
        Tone(96000, 23000);
        Tone(22050, 11020);
        check(!Spectrum.Levels[54..].ContainsAnyExcept(0d), "低采样率音频不复制高频能量");
        Spectrum.DrawFrame(null);
        UpdateFrequencyScale();
        await File.WriteAllLinesAsync(file, ["文本首行", "文本第二行"]);
        await LoadLyricsForCurrent(file);
        await Task.Delay(80);
        check(PlainLyrics.IsVisible && PlainLyrics.Items.Count == 2 && !LyricsList.IsVisible, "纯文本歌词保留手动滚动");
    }
}
