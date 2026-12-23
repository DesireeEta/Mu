using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MuTing;

public partial class MainWindow
{
    // 空列表和无封面歌曲共用一张内存中的唱片图，不依赖外部图片。
    static BitmapSource CreateDefaultCover()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var center = new Point(300, 300);
            void Disc(double radius, Brush fill) => dc.DrawEllipse(fill, null, center, radius, radius);
            LinearGradientBrush Gradient(string start, string end) =>
                new(Scheme.Parse(start), Scheme.Parse(end), 55);
            dc.DrawRectangle(Gradient("#30475E", "#151A27"), null, new Rect(0, 0, 600, 600));
            Disc(230, Scheme.Brush(Scheme.Parse("#080E18")));
            var vinyl = Gradient("#0E1522", "#101621");
            vinyl.GradientStops.Add(new GradientStop(Scheme.Parse("#384758"), .27));
            vinyl.GradientStops.Add(new GradientStop(Scheme.Parse("#0D111A"), .48));
            vinyl.GradientStops.Add(new GradientStop(Scheme.Parse("#273543"), .72));
            Disc(224, vinyl);
            var groove = new Pen(new SolidColorBrush(Color.FromArgb(38, 153, 192, 226)), 1.4);
            for (int r = 96; r < 218; r += 5) dc.DrawEllipse(null, groove, center, r, r);
            Disc(82, Scheme.Brush(Scheme.Parse("#101926")));
            Disc(78, Gradient("#A7E6FF", "#509FDF"));
            Disc(12, Scheme.Brush(Scheme.Parse("#152337")));
        }
        var bitmap = new RenderTargetBitmap(600, 600, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
