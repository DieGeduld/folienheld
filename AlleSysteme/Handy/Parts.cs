using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static Folienheld.Look;

namespace Folienheld;

/// Bausteine, die es nur am Handy gibt. Sie sehen aus wie in der jetzigen iPhone-App.
static class Parts
{
    public const string Back = "M15.5,4 L7.5,12 L15.5,20", Forward = "M8.5,4 L16.5,12 L8.5,20",
        Tick = "M4.5,12.5 L10,18 L20,6.5", Laptop = "M4,5 H20 V16 H4 Z M1.5,19.5 H22.5", More = "M12,1.5 A10.5,10.5 0 1 1 11.99,1.5 Z M7,12 L7.01,12 M12,12 L12.01,12 M17,12 L17.01,12";

    /// Gezeichnet in einem Feld von 24 mal 24
    public static Control Icon(string data, double size, double thickness, string? color = null)
    {
        var path = new Avalonia.Controls.Shapes.Path { Width = 24, Height = 24, Data = Geometry.Parse(data), StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Stroke = Brushes.White };
        if (color is not null) path.Tint(Shape.StrokeProperty, color);
        return new Viewbox { Width = size, Height = size, Child = path };
    }

    /// Wie am iPhone: Ein gedrückter oder gesperrter Knopf wird blasser. Die Vorlage des Themas wechselte stattdessen die Farben.
    public static readonly FuncControlTemplate<Button> Flat = new((b, names) =>
    {
        var face = new ContentPresenter
        {
            Name = "PART_ContentPresenter",
            [!ContentPresenter.ContentProperty] = b[!ContentControl.ContentProperty],
            [!ContentPresenter.BackgroundProperty] = b[!TemplatedControl.BackgroundProperty],
            [!ContentPresenter.CornerRadiusProperty] = b[!TemplatedControl.CornerRadiusProperty],
            [!ContentPresenter.PaddingProperty] = b[!TemplatedControl.PaddingProperty],
            [!ContentPresenter.HorizontalContentAlignmentProperty] = b[!ContentControl.HorizontalContentAlignmentProperty],
            [!ContentPresenter.VerticalContentAlignmentProperty] = b[!ContentControl.VerticalContentAlignmentProperty]
        }.RegisterInNameScope(names);
        void Dim() => face.Opacity = !b.IsEffectivelyEnabled ? 0.45 : b.IsPressed ? 0.5 : 1;
        b.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Button.IsPressedProperty || e.Property == InputElement.IsEffectivelyEnabledProperty) Dim(); };
        Dim();
        return face;
    });

    /// Knopf ohne Fläche
    public static Button Plain(object content, Action action)
    {
        var b = new Button
        {
            Template = Flat, Content = content, Background = Brushes.Transparent, Padding = new(8, 0), MinHeight = 44, MinWidth = 44,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };
        b.Click += (_, _) => action();
        return b;
    }

    /// Knopf mit runden Enden, blau oder grau
    public static Button Round(object content, Action action, bool main = false)
    {
        var b = Plain(content, action).Tint(TemplatedControl.BackgroundProperty, main ? "Blue" : "Seat");
        (b.Padding, b.MinHeight, b.FontSize, b.FontWeight, b.VerticalAlignment) = (new(24, 0), 50, 19, main ? FontWeight.Bold : FontWeight.Medium, VerticalAlignment.Stretch);
        if (main) b.Foreground = Brushes.White;
        b.SizeChanged += (_, e) => b.CornerRadius = new(Math.Min(e.NewSize.Width, e.NewSize.Height) / 2);   // ein größerer Wert ergäbe eine Ellipse
        return b;
    }

    /// Kleiner grauer Knopf mit runden Enden
    public static Button Small(string text, Action action)
    {
        var b = Round(Text(text, 15, FontWeight.Medium, "Link"), action);
        (b.Padding, b.MinHeight, b.MinWidth) = (new(14, 0), 36, 52);
        return b;
    }

    /// Zurück und Weiter. In die Mitte passt noch etwas.
    public static Grid Turn(Remote remote, bool main, Control? middle = null)
    {
        Button Arrow(string icon, Message command, string name) => Round(Icon(icon, main ? 46 : 26, main ? 2.8 : 3, main ? null : "Link"), () => remote.Send(command), main).Named(name);
        var (back, next) = (Arrow(Back, new Previous(), "Zurück"), Arrow(Forward, new Next(), "Weiter"));
        back.Padding = next.Padding = new(0);
        Grid.SetColumn(next, 2);
        var row = new Grid { ColumnDefinitions = new("*,Auto,*"), ColumnSpacing = middle is null ? 6 : 0, Children = { back, next } };
        if (middle is null) return row;
        Grid.SetColumn(middle, 1);
        row.Children.Add(middle);
        return row;
    }

    /// Umschalter zwischen Ansichten
    public static Border Tabs(string[] names, Action<int> pick)
    {
        var row = new UniformGrid { Rows = 1 };
        foreach (var (i, name) in names.Index())
        {
            var tab = new RadioButton
            {
                Content = name, GroupName = "Ansicht", IsChecked = i == 0, Padding = new(0), MinHeight = 36, HorizontalAlignment = HorizontalAlignment.Stretch,
                Template = new FuncControlTemplate<RadioButton>((b, _) =>
                {
                    var label = Text((string)b.Content!, 15, FontWeight.SemiBold);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    var face = new Border { CornerRadius = new(18), IsVisible = b.IsChecked == true }.Tint(Border.BackgroundProperty, "Tab");
                    b.IsCheckedChanged += (_, _) => face.IsVisible = b.IsChecked == true;
                    return new Panel { Background = Brushes.Transparent, Children = { face, label } };
                })
            };
            tab.IsCheckedChanged += (_, _) => { if (tab.IsChecked == true) pick(i); };
            row.Children.Add(tab);
        }
        return new Border { CornerRadius = new(20), Padding = new(2), Child = row }.Tint(Border.BackgroundProperty, "Seat");
    }

    public static T At<T>(this T control, int row, int column = 0, int rows = 1, int columns = 1) where T : Control
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetRowSpan(control, rows);
        Grid.SetColumnSpan(control, columns);
        return control;
    }

    /// Setzt nur, was neu ist: Jede Meldung vom Rechner frischt alles auf.
    public static void Say(this TextBlock block, string? text)
    {
        block.IsVisible = !string.IsNullOrEmpty(text);
        if (block.Text != text) block.Text = text;
    }
}
