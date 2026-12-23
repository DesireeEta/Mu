using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace MuTing;
public partial class MainWindow
{
    bool InDetails => Details.Visibility == Visibility.Visible;
    readonly DispatcherTimer visualClock = new() { Interval = TimeSpan.FromMilliseconds(33) };
    int lyricRequest;
    LyricsFile? lyrics;
    int highlighted = -1;
    // 播放高亮由时间戳决定。滚轮只改变画面中心，不改变选中项和播放进度。
    public static readonly DependencyProperty LyricCenterProperty = DependencyProperty.Register(
        nameof(LyricCenter), typeof(int), typeof(MainWindow), new PropertyMetadata(-1));
    public int LyricCenter
    {
        get => (int)GetValue(LyricCenterProperty);
        private set => SetValue(LyricCenterProperty, value);
    }
    readonly DispatcherTimer lyricReturn = new();
    bool previewingLyrics;
    int wheelRemainder;

    void ScrollLyrics(object sender, MouseWheelEventArgs e)
    {
        if (lyrics is not { Timed: true, Lines.Count: > 0 } file || e.Delta == 0) return;
        e.Handled = true;
        if (Math.Sign(e.Delta) != Math.Sign(wheelRemainder)) wheelRemainder = 0;
        wheelRemainder += e.Delta;
        int steps = wheelRemainder / Mouse.MouseWheelDeltaForOneLine;
        wheelRemainder %= Mouse.MouseWheelDeltaForOneLine;
        if (steps != 0)
        {
            int anchor = Math.Max(0, LyricCenter);
            int target = Math.Clamp(anchor - steps, 0, file.Lines.Count - 1);
            if (target != anchor)
            {
                previewingLyrics = true;
                LyricCenter = target;
                LyricSource.Visibility = Visibility.Collapsed;
                ReturnToPlaying.Content = Tr("ReturnLine", Track.Clock(file.Lines[target].Start));
                ReturnToPlaying.Visibility = Visibility.Visible;
            }
        }
        ScheduleLyricReturn();
    }

    void ScheduleLyricReturn()
    {
        lyricReturn.Stop();
        if (!previewingLyrics || !preferences.AutoReturnLyrics) return;
        lyricReturn.Interval = TimeSpan.FromSeconds(preferences.LyricReturnSeconds);
        lyricReturn.Start();
    }

    void FollowLyrics()
    {
        lyricReturn.Stop();
        wheelRemainder = 0;
        previewingLyrics = false;
        ReturnToPlaying.Visibility = Visibility.Collapsed;
        LyricSource.Visibility = Visibility.Visible;
        LyricCenter = highlighted;
    }

    void ReturnToLyric(object sender, RoutedEventArgs e) => FollowLyrics();

    void ToggleDetails(object sender, RoutedEventArgs e) => ShowDetails(!InDetails);

    void ShowDetails(bool show, bool autoLoad = true)
    {
        if (show && current == null) { Notice(Tr("SelectFirst")); return; }
        if (InDetails == show) return;
        CancelMove();
        Lists.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Details.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ShowBackdrop(preferences.BlurDetails);
        CoverButton.ToolTip = TitleButton.ToolTip = show ? Tr("Back") : Tr("ShowDetails");
        if (show)
        {
            Toast.Visibility = Visibility.Collapsed;
            Back.Focus();
            if (autoLoad) _ = LoadLyricsForCurrent();
        }
        else
        {
            lyricRequest++;
            FollowLyrics();
            lyrics = null;
            LyricsList.ItemsSource = null;
            PlainLyrics.ItemsSource = null;
            CoverButton.Focus();
        }
        UpdateSpectrum();
    }
    void UpdateSpectrum()
    {
        if (InDetails && player.Playing && trayIcon?.Visible != true)
        {
            UpdateFrequencyScale();
            visualClock.Start();
        }
        else
        {
            visualClock.Stop();
            if (InDetails) UpdateFrequencyScale();
            Spectrum.DrawFrame(null);
        }
    }
    void UpdateFrequencyScale()
    {
        var rate = player.Samples?.WaveFormat.SampleRate ?? current?.SampleRate ?? 0;
        Spectrum.SetRate(rate);
        if (FrequencyLabels.Children.Count == 0)
        {
            // 相邻频段共用一个边界刻度，首尾分别对齐频谱两端。
            for (int i = 0; i <= SpectrumView.BandCount; i++)
            {
                double hz = SpectrumView.Frequency(i);
                FrequencyLabels.Children.Add(new TextBlock
                {
                    Text = hz == 0 ? "0 Hz" : hz < 1000 ? $"{Math.Round(hz):0}" : $"{hz / 1000.0:0.#}k",
                    ToolTip = $"{hz} Hz"
                });
            }
        }
        FitFrequencyScale();
    }
    void SpectrumSizeChanged(object sender, SizeChangedEventArgs e) => FitFrequencyScale();
    void FitFrequencyScale()
    {
        if (FrequencyLabels == null) return;
        double width = SpectrumBox.ActualWidth;
        double cell = width / SpectrumView.BandCount;
        bool fits = cell >= 50 && SpectrumBox.ActualHeight >= 92;
        double right = double.NegativeInfinity;
        for (int i = 0; fits && i < FrequencyLabels.Children.Count; i++)
        {
            var tick = (TextBlock)FrequencyLabels.Children[i];
            tick.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = tick.DesiredSize.Width;
            double left = Math.Clamp(i * cell - w / 2, 0, width - w);
            fits = left >= right + 6;
            Canvas.SetLeft(tick, left);
            Canvas.SetBottom(tick, 0);
            right = left + w;
        }
        FrequencyLabels.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
    }

    void VisualTick(object? sender, EventArgs e)
    {
        Spectrum.DrawFrame(player.Playing ? player.Samples : null);
        if (player.Playing && !seeking) SyncLyrics();
    }
    async void ChooseLyrics(object sender, RoutedEventArgs e)
    {
        var track = current;
        if (track == null) return;
        var dialog = new OpenFileDialog { Title = Tr("LoadSubtitles"), Filter = Tr("LyricsFilter"),
            InitialDirectory = Path.GetDirectoryName(track.Path) ?? "" };
        if (dialog.ShowDialog(this) == true)
        {
            if (track == current) await LoadLyricsForCurrent(dialog.FileName);
            else Notice(Tr("TrackChanged"));
        }
    }
    void LyricsMenu(object sender, RoutedEventArgs e)
    {
        Menu((FrameworkElement)sender, false,
            (Tr("Follow"), FollowLyrics),
            (Tr("AutoLyrics"), () =>
            {
                if (current == null) return;
                preferences.Lyrics.Remove(current.Key);
                Save();
                _ = LoadLyricsForCurrent();
            }));
    }
    async Task LoadLyricsForCurrent(string? explicitPath = null)
    {
        if (current is not { } track || !InDetails) return;
        int request = ++lyricRequest;
        preferences.Lyrics.TryGetValue(track.Key, out var preferred);
        if (explicitPath == null)
        {
            FollowLyrics();
            lyrics = null;
            LyricsList.ItemsSource = null;
            PlainLyrics.ItemsSource = null;
            NoLyrics.Visibility = Visibility.Visible;
            LyricPrompt.Text = Tr("Finding");
            LyricSource.Text = "";
        }
        LyricsFile? result = null;
        try
        {
            result = await Task.Run(() => explicitPath == null
                ? LyricsFile.Auto(track, preferred) : LyricsFile.Read(explicitPath));
        }
        catch { }
        if (request != lyricRequest || current != track || closed || !InDetails) return;
        if (result is not { Lines.Count: > 0 })
        {
            if (explicitPath != null) Notice(Tr("LyricsError"));
            if (lyrics == null) LyricPrompt.Text = Tr("NoLyrics");
            return;
        }
        if (explicitPath != null)
        {
            preferences.Lyrics[track.Key] = explicitPath;
            Save();
        }
        lyrics = result;
        highlighted = -1;
        FollowLyrics();
        NoLyrics.Visibility = Visibility.Collapsed;
        LyricSource.Text = result.Timed ? Tr("Synced") : Tr("Plain");
        LyricSource.ToolTip = result.Label;
        LyricsList.Visibility = result.Timed ? Visibility.Visible : Visibility.Collapsed;
        PlainLyrics.Visibility = result.Timed ? Visibility.Collapsed : Visibility.Visible;
        LyricsList.SelectedIndex = -1;
        LyricsList.ItemsSource = result.Timed ? result.Lines : null;
        PlainLyrics.ItemsSource = result.Timed ? null : result.Lines;
        if (result.Timed) SyncLyrics();
        else PlainLyrics.ScrollIntoView(result.Lines[0]);
    }
    void SyncLyrics()
    {
        if (lyrics is not { Timed: true } file) return;
        double time = player.Playing && !seeking ? Math.Max(0, player.Position - .11) : position;
        int index = file.At(time);
        if (index == highlighted) return;
        highlighted = index;
        LyricsList.SelectedIndex = index;
        if (!previewingLyrics) LyricCenter = index;
    }
    void ClickLyric(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (lyrics is { Timed: true } && sender is ListBoxItem { DataContext: Cue cue })
        {
            Jump(cue.Start);
        }
    }
}
