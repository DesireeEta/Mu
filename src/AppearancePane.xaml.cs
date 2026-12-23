using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MuTing;

public partial class AppearancePane : UserControl
{
    public event Action? ValidityChanged;
    public bool HasValidColor { get; private set; } = true;
    public Func<Scheme, bool, bool>? Preview;
    public int Choice { get; private set; }
    public string DirectoryPath { get; private set; } = "";
    public Scheme Custom { get; private set; } = Scheme.CustomDefault;
    public bool Blurred => Blur.IsChecked == true;
    Scheme Active => Choice == Scheme.Presets.Length ? Custom : Scheme.Presets[Choice];
    int field;
    bool syncing;
    readonly List<Border> tileBorders = [], fieldBorders = [];
    readonly List<Ellipse> dots = [];
    readonly List<TextBlock> codes = [];

    public AppearancePane()
    {
        InitializeComponent();
        foreach (var scheme in Scheme.Presets.Append(Custom))
        {
            var stack = new StackPanel();
            var face = new Border { Width = 65, Height = 32, CornerRadius = new(6), BorderThickness = new(1) };
            face.SetResourceReference(Border.BorderBrushProperty, "Divider");
            face.Child = new Ellipse { Width = 15, Height = 15 };
            stack.Children.Add(face);
            var title = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 13, Margin = new(0,5,0,0) };
            title.SetResourceReference(TextBlock.TextProperty, "L." + scheme.Name);
            stack.Children.Add(title);
            int index = tileBorders.Count;
            CreateChoice(Themes, tileBorders, stack, 70, () => SelectTheme(index));
        }
        foreach (var label in new[] { "BaseColor", "TextColor", "AccentColor" })
        {
            int index = fieldBorders.Count;
            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Ellipse { Width = 19, Height = 19, StrokeThickness = 1 };
            dot.SetResourceReference(Shape.StrokeProperty, "Divider");
            dots.Add(dot);
            var code = new TextBlock { FontFamily = new("Consolas"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            code.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            codes.Add(code);
            stack.Children.Add(dot);
            var fieldLabel = new TextBlock { FontSize = 13, Margin = new(6,0,6,0), VerticalAlignment = VerticalAlignment.Center };
            fieldLabel.SetResourceReference(TextBlock.TextProperty, "L." + label);
            stack.Children.Add(fieldLabel);
            stack.Children.Add(code);
            CreateChoice(Fields, fieldBorders, stack, 39, () => { field = index; Render(); });
        }
    }
    static void CreateChoice(Panel parent, List<Border> borders, FrameworkElement content, double height, Action choose)
    {
        var button = new Button { Height = height - 3, Content = content };
        button.Click += (_, _) => choose();
        var outline = new Border { Height = height, CornerRadius = new(10), Margin = new(4,0,4,0), BorderThickness = new(1.5), Child = button };
        borders.Add(outline);
        parent.Children.Add(outline);
    }
    public static Scheme SavedCustom(Preferences prefs) => prefs.CustomColors is [var bg, var text, var accent] &&
        prefs.CustomColors.All(Scheme.IsColor) ? new("Custom",bg,text,accent) : Scheme.CustomDefault;
    public static Scheme Saved(Preferences prefs) => prefs.Theme == Scheme.Presets.Length ? SavedCustom(prefs) :
        Scheme.Presets[Math.Clamp(prefs.Theme, 0, Scheme.Presets.Length - 1)];
    public void Begin(Preferences prefs)
    {
        Custom = SavedCustom(prefs);
        Blur.IsChecked = prefs.BlurDetails;
        ChooseDirectory(prefs.CoverDirectory ?? "");
        field = 2;
        SelectTheme(Math.Clamp(prefs.Theme, 0, Scheme.Presets.Length));
    }
    public void SelectTheme(int index)
    {
        Choice = index;
        Render();
    }
    void Render(bool preserveHex = false)
    {
        syncing = true;
        var adjusted = Preview?.Invoke(Active, Blurred) ?? false;
        Hint.Text = adjusted ? Tr("Contrast") : Tr("EditColor");
        SetValidity(true);
        for (int i = 0; i < tileBorders.Count; i++)
        {
            var tile = tileBorders[i];
            tile.SetResourceReference(Border.BorderBrushProperty, i == Choice ? "Accent" : "Divider");
            var scheme = i == Scheme.Presets.Length ? Custom : Scheme.Presets[i];
            var face = (Border)((StackPanel)((Button)tile.Child).Content).Children[0];
            face.Background = Scheme.Brush(Scheme.Parse(scheme.Background));
            ((Ellipse)face.Child).Fill = Scheme.Brush(Scheme.Parse(scheme.Highlight));
        }
        for (int i = 0; i < 3; i++)
        {
            var hex = Active.Fields[i];
            fieldBorders[i].SetResourceReference(Border.BorderBrushProperty, i == field ? "Accent" : "Divider");
            dots[i].Fill = Scheme.Brush(Scheme.Parse(hex));
            codes[i].Text = hex;
        }
        var color = Scheme.Parse(Active.Fields[field]);
        Red.Value = color.R;
        Green.Value = color.G;
        Blue.Value = color.B;
        if (!preserveHex) HexBox.Text = Scheme.Hex(color);
        syncing = false;
    }
    void SetColor(string color, bool typed)
    {
        var values = Active.Fields;
        values[field] = color;
        Custom = new("Custom", values[0], values[1], values[2]);
        Choice = Scheme.Presets.Length;
        Render(typed);
    }
    void SetValidity(bool valid)
    {
        if (HasValidColor == valid) return;
        HasValidColor = valid;
        ValidityChanged?.Invoke();
    }
    void HexChanged(object sender, TextChangedEventArgs e)
    {
        if (syncing) return;
        var value = "#" + HexBox.Text.TrimStart('#');
        if (Scheme.IsColor(value)) SetColor(value, true);
        else { Hint.Text = Tr("InvalidHex"); SetValidity(false); }
    }
    void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncing || !IsLoaded) return;
        SetColor(Scheme.Hex(Color.FromRgb((byte)Red.Value,(byte)Green.Value,(byte)Blue.Value)), false);
    }
    void Browse(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Tr("PickCover"), InitialDirectory = DirectoryPath };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) ChooseDirectory(dlg.FolderName);
    }
    internal void RefreshLanguage()
    {
        ChooseDirectory(DirectoryPath);
        if (HasValidColor) Render();
        else Hint.Text = Tr("InvalidHex");
    }
    public void ChooseDirectory(string path)
    {
        DirectoryPath = path;
        Folder.Text = path.Length > 0 ? path : Tr("NotSet");
        Folder.ToolTip = path.Length > 0 ? path : Tr("ImageTypes");
    }
    void ClearFolder(object sender, RoutedEventArgs e) => ChooseDirectory("");
    public void ResetTheme() { Custom = Scheme.CustomDefault; SelectTheme(0); }
    void BlurChanged(object sender, RoutedEventArgs e) => Preview?.Invoke(Active, Blurred);
}
