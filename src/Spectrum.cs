using NAudio.Dsp;
using NAudio.Wave;
using System.Windows;
using System.Windows.Media;

namespace MuTing;

// 在音量处理前复制少量最近的解码样本，音频线程不执行频谱分析或绘图。
public sealed class SpectrumInput(ISampleProvider source) : ISampleProvider
{
    public const int Size = 4096;
    readonly float[] ring = new float[Size];
    int cursor;
    public WaveFormat WaveFormat => source.WaveFormat;
    public int Read(float[] buffer, int offset, int count)
    {
        int read = source.Read(buffer, offset, count);
        int channels = WaveFormat.Channels;
        lock (ring)
        {
            for (int i = offset; i + channels <= offset + read; i += channels)
            {
                float sample = 0;
                for (int j = 0; j < channels; j++) sample += buffer[i + j];
                ring[cursor++ & (Size - 1)] = sample / channels;
            }
        }
        return read;
    }
    public void CopyTo(float[] dest)
    {
        lock (ring)
        {
            int start = cursor & (Size - 1);
            Array.Copy(ring, start, dest, 0, Size - start);
            Array.Copy(ring, 0, dest, Size - start, start);
        }
    }
}

public class SpectrumView : FrameworkElement
{
    const int Size = SpectrumInput.Size;
    public const int BandCount = 10;
    const int Bars = BandCount * 6;
    const int MaxFrequency = 24000;
    readonly double[] edges = new double[Bars + 1];
    public int SampleRate { get; private set; }
    // 对数轴无法直接表示 0。首段线性接入 46.875 Hz，其余九段各跨一个八度。
    public static double Frequency(double band) => band < 1
        ? band * MaxFrequency / 512.0 : MaxFrequency * Math.Pow(2, band - BandCount);

    public void SetRate(int sampleRate)
    {
        sampleRate = sampleRate > 0 ? sampleRate : 44100;
        if (sampleRate == SampleRate) return;
        SampleRate = sampleRate;
        Array.Clear(levels);
        for (int i = 0; i <= Bars; i++)
        {
            double hz = Frequency((double)i * BandCount / Bars);
            edges[i] = Math.Min(Size / 2, hz * Size / sampleRate);
        }
    }
    readonly float[] pcm = new float[Size];
    readonly float[] window = Enumerable.Range(0, Size).Select(i => (float)(.5 - .5 * Math.Cos(2 * Math.PI * i / (Size - 1)))).ToArray();
    readonly Complex[] bins = new Complex[Size];
    readonly double[] levels = new double[Bars];
    Brush[] colors = [];
    public void SetTint(Color accent)
    {
        var end = accent == Scheme.Parse(Scheme.Presets[0].Highlight) ? Color.FromRgb(133, 241, 218)
            : accent == Scheme.Parse(Scheme.Presets[1].Highlight) ? Color.FromRgb(5, 117, 158)
            : Scheme.Mix(accent, Color.FromRgb(240, 198, 127), .52);
        colors = Enumerable.Range(0, Bars).Select(i => (Brush)Scheme.Brush(Scheme.Mix(accent, end, (double)i / Bars))).ToArray();
        InvalidateVisual();
    }
    double BinPower(int j) => bins[j].X * bins[j].X + bins[j].Y * bins[j].Y;
    double PowerAt(double x)
    {
        int j = (int)x;
        double power = BinPower(j);
        return j == Size / 2 ? power : power + (BinPower(j + 1) - power) * (x - j);
    }
    internal ReadOnlySpan<double> Levels => levels;
    public double Peak => levels.Max();
    public void DrawFrame(SpectrumInput? input)
    {
        if (input == null)
        {
            Array.Clear(levels);
            InvalidateVisual();
            return;
        }
        input.CopyTo(pcm);
        for (int i = 0; i < Size; i++) bins[i] = new Complex { X = pcm[i] * window[i] };
        FastFourierTransform.FFT(true, 12, bins);
        SetRate(input.WaveFormat.SampleRate);
        for (int i = 0; i < Bars; i++)
        {
            double left = edges[i], right = edges[i + 1];
            if (left >= right) { levels[i] = 0; continue; }
            // 低频柱宽可能小于一个 FFT 频点，插值计算边界处的能量。
            double power = Math.Max(PowerAt(left), PowerAt(right));
            for (int j = (int)Math.Ceiling(left); j < right; j++)
                power = Math.Max(power, BinPower(j));
            double level = Math.Clamp((10 * Math.Log10(power + 1e-12) + 86 + 10.0 * i / Bars) / 68, 0, 1);
            levels[i] = Math.Max(level, levels[i] * .85);
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext context)
    {
        if (colors.Length != Bars || ActualWidth < 1 || ActualHeight < 1) return;
        double step = ActualWidth / Bars;
        double width = Math.Max(1, step * .62);
        for (int i = 0; i < Bars; i++)
        {
            double height = 3 + levels[i] * (ActualHeight - 3);
            context.DrawRoundedRectangle(colors[i], null, new Rect(step * (i + .5) - width / 2, ActualHeight - height, width, height), width / 2, width / 2);
        }
    }
}
