using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MuTing;

public sealed record Scheme(string Name, string Background, string Text, string Highlight)
{
    public static readonly Scheme[] Presets =
    [
        new("Black", "#121216", "#F8F7FA", "#78D2FF"),
        new("White", "#FAFBFD", "#202431", "#2459D3"),
        new("Navy", "#0B1B33", "#F1F6FF", "#7BC6FF"),
        new("Forest", "#09251F", "#F2FFF8", "#65E2B0"),
        new("Plum", "#321429", "#FFF2F9", "#FF94BD")
    ];
    public static Scheme CustomDefault => new("Custom", "#211F37", "#F8F6FF", "#BCA8FF");
    public string[] Fields => [Background, Text, Highlight];
    public bool Valid => Fields.All(IsColor);
    public static bool IsColor(string? value) => value is { Length: 7 } && value[0] == '#' &&
        uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);
    public static Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    public static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount), (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));
    public static SolidColorBrush Brush(Color value)
    {
        var brush = new SolidColorBrush(value);
        brush.Freeze();
        return brush;
    }
    static double Luminance(Color color)
    {
        static double Component(double x) => x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
        return .2126 * Component(color.R / 255d) + .7152 * Component(color.G / 255d) + .0722 * Component(color.B / 255d);
    }
    static Color On(Color color) => Luminance(color) > .18 ? Colors.Black : Colors.White;
    static double Contrast(Color a, Color b)
    {
        var x = Luminance(a) + .05;
        var y = Luminance(b) + .05;
        return Math.Max(x,y)/Math.Min(x,y);
    }
    static Color Legible(Color ink, Color bg, double ratio)
    {
        var c = ink;
        for (int i = 1; i <= 40 && Contrast(c, bg) < ratio; i++)
            c = Mix(ink, On(bg), i / 40d);
        return c;
    }
    public (Color accent, bool adjusted, bool light) Apply()
    {
        var bg = Parse(Background);
        var fg = Legible(Parse(Text), bg, 5.4);
        var accent = Legible(Parse(Highlight), bg, 4.5);
        bool light = On(bg) == Colors.Black;
        var resources = Application.Current.Resources;
        void Set(string key, Color color) => resources[key] = Brush(color);
        void Tint(string key, Color color, byte opacity) => Set(key, Color.FromArgb(opacity, color.R, color.G, color.B));
        Set("Base", bg);
        Set("Ink", fg);
        Set("Dim", Legible(Mix(bg, fg, .69), bg, 4.5));
        Set("Secondary", Legible(Mix(bg, fg, .83), bg, 4.5));
        Set("Accent", accent);
        Set("OnAccent", On(accent));
        Set("AccentHover", Mix(accent, On(bg), .14));
        Set("Surface", light ? Mix(bg, Colors.White, .55) : Mix(bg, fg, .065));
        Set("Pop", light ? Mix(bg, Colors.White, .88) : Mix(bg, fg, .105));
        Set("Divider", Mix(bg, fg, .18));
        Set("RailBack", Mix(bg, fg, .26));
        Tint("Soft", fg, light ? (byte)18 : (byte)22);
        Tint("Hover", fg, 34);
        Tint("Selection", accent, light ? (byte)25 : (byte)34);
        Tint("Scroll", fg, 72);
        var gradient = new RadialGradientBrush { Center = new(.16,.26), GradientOrigin = new(.16,.26), RadiusX = .58, RadiusY = .88 };
        gradient.GradientStops.Add(new(Mix(bg, accent, light ? .045 : .105), 0));
        gradient.GradientStops.Add(new(bg, 1));
        gradient.Freeze();
        resources["CanvasBrush"] = gradient;
        return (accent, fg != Parse(Text) || accent != Parse(Highlight), light);
    }
}
