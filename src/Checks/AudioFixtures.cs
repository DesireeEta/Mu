using System.IO;
using System.Windows.Media.Imaging;
using NAudio.Wave;

namespace MuTing;

public partial class MainWindow
{
    // 只在自检的独立工作目录生成音频。后续用例复用同一轮生成的带标签文件。
    string[] TestFiles()
    {
        var directory = Directory.CreateDirectory(Path.GetFullPath(".build/测试音频")).FullName;
        var paths = Enumerable.Range(1, 6).Select(i => Path.Combine(directory, $"{i:00}.mp3")).ToArray();
        if (paths.All(File.Exists)) return paths;

        var format = new WaveFormat(44100, 16, 2);
        var second = new byte[format.AverageBytesPerSecond];
        for (int i = 0; i < format.SampleRate; i++)
        {
            var sample = (short)(1200 * Math.Sin(2 * Math.PI * 440 * i / format.SampleRate));
            BitConverter.TryWriteBytes(second.AsSpan(i * 4), sample);
            BitConverter.TryWriteBytes(second.AsSpan(i * 4 + 2), sample);
        }
        using var pcm = new MemoryStream();
        for (int i = 0; i < 70; i++) pcm.Write(second);
        pcm.Position = 0;
        using var audio = new RawSourceWaveStream(pcm, format);
        MediaFoundationEncoder.EncodeToMp3(audio, paths[0], 160000);
        var jpeg = new JpegBitmapEncoder();
        jpeg.Frames.Add(BitmapFrame.Create(fallback));
        using var cover = new MemoryStream();
        jpeg.Save(cover);
        for (int i = paths.Length - 1; i >= 0; i--)
        {
            if (i > 0) File.Copy(paths[0], paths[i], true);
            using var file = TagLib.File.Create(paths[i]);
            file.Tag.Title = $"音轨 {i + 1:00}";
            file.Tag.Performers = ["音频测试"];
            file.Tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector(cover.ToArray())) { Type = TagLib.PictureType.FrontCover, MimeType = "image/jpeg" }];
            file.Save();
        }
        return paths;
    }
}
