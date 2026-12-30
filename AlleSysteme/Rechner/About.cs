using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using static Folienheld.Look;

namespace Folienheld;

/// Ein Stück Software in der App und seine Lizenz
sealed partial record Licence(string Name, string Terms, string Packages, string Text)
{
    /// Alles, was in der App für dieses System steckt, sie selbst zuerst. Ein iPhone darf keine Teile für andere Handys nennen. Die Liste schreibt lizenzen.py.
    public static IEnumerable<Licence> In(string system)
    {
        using var file = new StreamReader(typeof(Licence).Assembly.GetManifestResourceStream("Lizenzen.txt")!);
        foreach (var part in file.ReadToEnd().ReplaceLineEndings("\n").Split("=== ", StringSplitOptions.RemoveEmptyEntries))
        {
            var (end, title) = (part.IndexOf("\n\n", StringComparison.Ordinal), part.Split('\n')[0].Split(" | "));
            if (part[..end].Split('\n').FirstOrDefault(l => l.StartsWith($"{system}: ", StringComparison.Ordinal)) is { } own)
                yield return new(title[0], title[1], own[(system.Length + 2)..], part[end..].Trim());
        }
    }

    /// Die Zeilen sind für einen breiten Bildschirm umbrochen. Nur nach einer kurzen ist wirklich etwas zu Ende.
    public IEnumerable<string> Paragraphs => Text.Split("\n\n").Select(p => Wrapped().Replace(Indent().Replace(p, ""), " "));

    [GeneratedRegex("^[ \t]+", RegexOptions.Multiline)] private static partial Regex Indent();
    [GeneratedRegex("(?<=.{50})\n")] private static partial Regex Wrapped();
}

/// Webseite, Datenschutz und Lizenzen, unten in beiden Apps
static class About
{
    public static Control Links(Action licences, double size, double height)
    {
        var third = new HyperlinkButton { Content = "Lizenzen" };
        third.Click += (_, _) => licences();
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { To("Webseite", ""), To("Datenschutz", "datenschutz.html"), third } };
        foreach (var link in row.Children.Cast<HyperlinkButton>()) (link.Tint(TemplatedControl.ForegroundProperty, "Link").FontSize, link.MinHeight, link.Padding) = (size, height, new(10, 0));
        return row;

        static HyperlinkButton To(string name, string page) => new() { Content = name, NavigateUri = new($"https://folienheld.at/{page}") };
    }

    /// Zuerst, was drinsteckt, darunter alle Texte. Das sind an die hundert Seiten, darum entsteht nur, was gerade zu sehen ist. Gehört in etwas, das rollt.
    public static Control Licences()
    {
        var all = Licence.In(OperatingSystem.IsIOS() ? "iPhone" : OperatingSystem.IsAndroid() ? "Android" : OperatingSystem.IsWindows() ? "Windows" : "Mac").ToArray();
        List<Func<Control>> rows = [() => Text("Folienheld baut auf der Arbeit vieler anderer auf. Danke dafür! Das alles steckt in dieser App, die Lizenztexte stehen darunter.", 15)];
        foreach (var l in all[1..]) rows.Add(() => new StackPanel { Margin = new(0, 14, 0, 0), Children = { Text($"{l.Name} – {l.Terms}", 15, FontWeight.SemiBold), Text(l.Packages, 12, color: "Quiet") } });
        foreach (var l in all)
        {
            rows.Add(() => Spaced(Text(l.Name, 20, FontWeight.Bold), 40));
            foreach (var p in l.Paragraphs) rows.Add(() => Spaced(Text(p, 12), 8));
        }
        return new ItemsControl { ItemsSource = rows, ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()), ItemTemplate = new FuncDataTemplate<Func<Control>>((make, _) => make?.Invoke()) };

        static Control Spaced(Control text, double above)
        {
            text.Margin = new(0, above, 0, 0);
            return text;
        }
    }
}
