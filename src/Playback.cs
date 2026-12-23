using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Windows.Threading;
namespace MuTing;

public sealed class Playback(Dispatcher dispatcher) : IDisposable
{
    public event Action<bool>? Ended;
    WaveOutEvent? output;
    WaveStream? reader;
    VolumeSampleProvider? gain;
    public SpectrumInput? Samples { get; private set; }
    double volume;
    public double Volume
    {
        get => volume;
        set
        {
            volume = Math.Clamp(value, 0, 100);
            if (gain != null) gain.Volume = (float)(volume / 100);
        }
    }
    public bool Playing => output?.PlaybackState == PlaybackState.Playing;
    public bool Loaded => reader != null;
    public double Duration => reader?.TotalTime.TotalSeconds ?? 0;
    public double Position => reader?.CurrentTime.TotalSeconds ?? 0;

    public void Open(string file, double offset)
    {
        Dispose();
        try
        {
            reader = System.IO.Path.GetExtension(file).ToLowerInvariant() is ".aif" or ".aiff"
                ? new AiffFileReader(file) : new MediaFoundationReader(file);
            if (offset > 0 && offset < Duration) Seek(offset);
            Samples = new SpectrumInput(reader.ToSampleProvider());
            gain = new VolumeSampleProvider(Samples);
            Volume = volume;
            var device = new WaveOutEvent { DesiredLatency = 135, NumberOfBuffers = 3 };
            output = device;
            device.PlaybackStopped += (_, e) => dispatcher.InvokeAsync(() =>
            {
                if (output != device) return;
                Dispose();
                Ended?.Invoke(e.Exception != null);
            });
            device.Init(new SampleToWaveProvider16(gain));
        }
        catch { Dispose(); throw; }
    }
    public void Play() => output?.Play();
    public void Pause() => output?.Pause();
    public void Seek(double position)
    {
        if (reader != null)
            reader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(position, 0, Math.Max(0, Duration - .08)));
    }
    public void Dispose()
    {
        var device = output;
        output = null;
        device?.Dispose();
        gain = null;
        Samples = null;
        reader?.Dispose();
        reader = null;
    }
}
