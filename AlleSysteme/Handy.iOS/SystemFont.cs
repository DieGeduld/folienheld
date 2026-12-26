using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Foundation;
using UIKit;

namespace Folienheld;

/// Setzt Text in der Systemschrift so breit wie Apple. Avalonia nimmt sonst für jede Stärke und Größe die Abstände der normalen Schrift in
/// 28 Punkt, und vor allem Fettes stünde viel zu eng. Nennt man ihm Stärke und Größe als Achsen der Schrift, fehlt nur noch Apples Laufweite.
/// Die kennt es nicht, also wird sie an Apples eigener Ausgabe gemessen.
static class SystemFont
{
    public const string Name = ".AppleSystemUIFont";
    static readonly Dictionary<(double Size, FontWeight Weight), (FontVariationSettings Axes, double Spacing)> known = [];

    /// Gilt ab hier für jeden Text der App. Vor der ersten Ansicht aufrufen.
    public static void Use()
    {
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) => Fit(text));
        TextBlock.FontSizeProperty.Changed.AddClassHandler<TextBlock>((text, _) => Fit(text));
        TextBlock.FontWeightProperty.Changed.AddClassHandler<TextBlock>((text, _) => Fit(text));
    }

    static void Fit(TextBlock text)
    {
        var look = (text.FontSize, text.FontWeight);
        if (!known.TryGetValue(look, out var fit)) known[look] = fit = Measure(text.FontSize, text.FontWeight);
        text.FontVariations = fit.Axes;
        if (text.LetterSpacing == 0 || known.Values.Any(k => k.Spacing == text.LetterSpacing)) text.LetterSpacing = fit.Spacing;   // sonst ist der Abstand Absicht
    }

    static (FontVariationSettings, double) Measure(double size, FontWeight weight)
    {
        const string sample = "Folienheld";
        var axes = FontVariationSettings.Parse(FormattableString.Invariant($"wght={(int)weight},opsz={Math.Clamp(size, 17, 28)}"));
        var apple = new NSAttributedString(sample, new UIStringAttributes
        {
            Font = UIFont.SystemFontOfSize((nfloat)size, weight switch { FontWeight.Bold => UIFontWeight.Bold, FontWeight.SemiBold => UIFontWeight.Semibold, FontWeight.Medium => UIFontWeight.Medium, _ => UIFontWeight.Regular })
        }).Size.Width;
        using var here = new TextLayout(sample, new Typeface(Name, FontStyle.Normal, weight, FontStretch.Normal, axes), size, null);
        return (axes, (apple - here.WidthIncludingTrailingWhitespace) / sample.Length);
    }
}
