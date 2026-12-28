using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;

namespace Folienheld;

/// Farben und Bausteine, die alle Fenster teilen, auch die der App am Handy. Helle und dunkle Fassung richten sich nach dem System.
static class Look
{
    /// Das Blau vom iPhone. Für Knöpfe nimmt das Thema eine dunklere Stufe davon, damit weiße Schrift gut lesbar ist.
    static readonly Color Blue = Color.Parse("#0088FF");

    public static void Apply(Application app)
    {
        app.Styles.Add(new Fluent2Theme { Palettes = { [ThemeVariant.Light] = new ColorPaletteResources { Accent = Blue }, [ThemeVariant.Dark] = new ColorPaletteResources { Accent = Blue } } });
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = Colors(("Sheet", "#FFFFFF"), ("Blue", "#0088FF"), ("Link", "#0066CC"), ("Tab", "#FFFFFF"), ("Page", "#F1F2F6"), ("Card", "#FFFFFF"), ("Quiet", "#5F6472"), ("Line", "#E3E5EB"), ("Warn", "#A34700"), ("Good", "#1F8A43"), ("Seat", "#F1F1F4"), ("One", "#FFEDA6"), ("Two", "#B8EBC5"), ("Three", "#71D88B"));
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = Colors(("Sheet", "#000000"), ("Blue", "#0088FF"), ("Link", "#58ABFF"), ("Tab", "#62656F"), ("Page", "#1B1C20"), ("Card", "#282A30"), ("Quiet", "#A9AEBB"), ("Line", "#3A3D46"), ("Warn", "#FFB067"), ("Good", "#5FD487"), ("Seat", "#34363E"), ("One", "#6B5A12"), ("Two", "#245C35"), ("Three", "#2F8A4B"));

        static ResourceDictionary Colors(params (string Name, string Code)[] colors)
        {
            var all = new ResourceDictionary();
            foreach (var (name, code) in colors) all[name] = new SolidColorBrush(Color.Parse(code));
            return all;
        }
    }

    /// Farbe eines Platzes, je nachdem, wie oft sich jemand heute gemeldet hat
    public static string Shade(int count) => count switch { < 1 => "Seat", 1 => "One", 2 => "Two", _ => "Three" };

    /// Setzt eine der Farben oben, sie wechselt dann mit dem Modus.
    public static T Tint<T>(this T control, AvaloniaProperty property, string color) where T : Control
    {
        control[!property] = new DynamicResourceExtension(color);
        return control;
    }

    public static string Slides(int count) => count == 1 ? "1 Folie" : $"{count} Folien";

    public static TextBlock Text(string text = "", double size = 14, FontWeight weight = FontWeight.Normal, string? color = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        return color is null ? t : t.Tint(TextBlock.ForegroundProperty, color);
    }

    public static Border Card(params Control[] rows)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.AddRange(rows);
        return new Border { CornerRadius = new(12), Padding = new(16, 14), Child = stack }.Tint(Border.BackgroundProperty, "Card");
    }

    public static Button Button(string text, Action action, bool main = false)
    {
        var b = new Button { Content = text, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (main) b.Classes.Add("accent");
        b.Click += (_, _) => action();
        return b;
    }

    /// Links das eine, rechts das andere
    public static Grid Row(Control left, Control right)
    {
        Grid.SetColumn(right, 1);
        return new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 10, Children = { left, right } };
    }

    /// Name für Vorleseprogramme, wo kein Text danebensteht
    public static T Named<T>(this T control, string name) where T : Control
    {
        AutomationProperties.SetName(control, name);
        ToolTip.SetTip(control, name);
        return control;
    }
}
