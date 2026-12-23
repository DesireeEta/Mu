using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MuTing;

// 同步歌词以当前句为原点排版，不依赖滚动条的最大偏移量。
public sealed class CenteredLyricsPanel : VirtualizingPanel
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line), typeof(int), typeof(CenteredLyricsPanel),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsMeasure |
            FrameworkPropertyMetadataOptions.AffectsArrange));
    public int Line { get => (int)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    public static readonly DependencyProperty IsCenterProperty = DependencyProperty.RegisterAttached(
        "IsCenter", typeof(bool), typeof(CenteredLyricsPanel), new PropertyMetadata(false));
    public static bool GetIsCenter(DependencyObject row) => (bool)row.GetValue(IsCenterProperty);
    public static void SetIsCenter(DependencyObject row, bool value) => row.SetValue(IsCenterProperty, value);

    int first;
    int lastAnchor = -1;
    Size lastSize;
    readonly CubicEase ease = new() { EasingMode = EasingMode.EaseOut };
    static readonly TimeSpan SlideTime = TimeSpan.FromMilliseconds(310);

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        lastAnchor = -1;
        base.OnItemsChanged(sender, args);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        int count = owner?.Items.Count ?? 0;
        if (count == 0) return new Size();
        int anchor = Math.Clamp(Line, 0, count - 1);
        int radius = (int)Math.Ceiling(availableSize.Height / (2 * 44)) + 3;
        first = Math.Max(0, anchor - radius);
        int end = Math.Min(count, anchor + radius + 1);
        var children = InternalChildren;
        var generator = ItemContainerGenerator;

        // 只保留当前行附近的歌词以及滚动所需的缓冲行。
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var pos = new GeneratorPosition(i, 0);
            int index = generator.IndexFromGeneratorPosition(pos);
            if (index >= first && index < end) continue;
            generator.Remove(pos, 1);
            RemoveInternalChildRange(i, 1);
        }
        var start = generator.GeneratorPositionFromIndex(first);
        using (generator.StartAt(start, GeneratorDirection.Forward, true))
        {
            for (int index = first; index < end; index++)
            {
                var child = (UIElement)generator.GenerateNext(out bool created);
                if (created)
                {
                    InsertInternalChild(index - first, child);
                    generator.PrepareItemContainer(child);
                    child.RenderTransform = new TranslateTransform();
                }
                SetIsCenter(child, index == Line);
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            }
        }
        return availableSize;
    }

    protected override Size ArrangeOverride(Size size)
    {
        var children = InternalChildren;
        if (children.Count == 0) return size;
        int center = Math.Clamp(Line - first, 0, children.Count - 1);
        int anchor = first + center;
        bool resized = size != lastSize;
        bool move = lastAnchor >= 0 && anchor != lastAnchor && !resized;
        double y = (size.Height - children[center].DesiredSize.Height) / 2;
        for (int i = 0; i < center; i++) y -= children[i].DesiredSize.Height;

        for (int i = 0; i < children.Count; i++)
        {
            var row = children[i];
            var offset = (TranslateTransform)row.RenderTransform;
            double h = row.DesiredSize.Height;
            double previous = VisualTreeHelper.GetOffset(row).Y + row.RenderSize.Height / 2 + offset.Y;
            bool alreadyVisible = row.IsArrangeValid || row.RenderSize.Height > 0;
            row.Arrange(new Rect(0, y, size.Width, h));
            // 高亮句固定在正中。让上下文移动，刚离开中心的行渐显，避免叠字。
            if (resized || lastAnchor < 0 || i == center)
            {
                offset.BeginAnimation(TranslateTransform.YProperty, null);
                row.BeginAnimation(OpacityProperty, null);
            }
            else if (move)
            {
                double delta = previous - (y + h / 2);
                if (!alreadyVisible || Math.Abs(anchor - lastAnchor) > 1)
                    delta = Math.Sign(anchor - lastAnchor) * 44;
                double shift = Math.Clamp(delta, -96, 96);
                bool entering = (i - center) * shift < 0;
                if (entering)
                {
                    // 两行各有 10 像素内边距，进入时只允许内边距重合。
                    double room = Math.Max(0, Math.Abs(y + h / 2 - size.Height / 2)
                        - (children[center].DesiredSize.Height + h) / 2 + 17);
                    shift = Math.CopySign(Math.Min(Math.Abs(shift), room), shift);
                }
                var scroll = new DoubleAnimation(shift, 0, SlideTime)
                {
                    EasingFunction = ease, FillBehavior = FillBehavior.Stop
                };
                offset.BeginAnimation(TranslateTransform.YProperty, scroll, HandoffBehavior.SnapshotAndReplace);
                var fade = entering && Math.Abs(i - center) == 1
                    ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)) { FillBehavior = FillBehavior.Stop }
                    : null;
                row.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            }
            y += h;
        }
        lastAnchor = anchor;
        lastSize = size;
        return size;
    }
}
