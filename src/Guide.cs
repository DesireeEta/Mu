using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MuTing;

public partial class MainWindow
{
    TextBlock? shortcutHeading;

    void OpenGuide()
    {
        if (GuideText.Children.Count == 0)
        {
            using var reader = new StreamReader(typeof(App).Assembly.GetManifestResourceStream("Guide." + Locale.Current)!);
            reader.ReadLine(); // 版本已显示在面板标题中。
            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                bool heading = !char.IsWhiteSpace(line[0]);
                var block = new TextBlock
                {
                    Text = line.Trim(), TextWrapping = TextWrapping.Wrap,
                    FontSize = heading ? 16 : 14, LineHeight = 23,
                    FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
                    Margin = new Thickness(0, heading && GuideText.Children.Count > 0 ? 16 : 0, 0, 6)
                };
                block.SetResourceReference(TextBlock.ForegroundProperty, heading ? "Accent" : "Ink");
                GuideText.Children.Add(block);
                if (block.Text == Tr("Shortcuts")) shortcutHeading = block;
            }
        }
        OpenPanel(Guide);
        GuideScroll.ScrollToTop();
        GuideScroll.Focus();
    }

    void JumpToShortcuts(object sender, RoutedEventArgs e)
    {
        if (shortcutHeading != null)
            GuideScroll.ScrollToVerticalOffset(shortcutHeading.TranslatePoint(new Point(), GuideText).Y);
    }

    void CloseGuide(object sender, RoutedEventArgs e) => CloseOverlay();
}
