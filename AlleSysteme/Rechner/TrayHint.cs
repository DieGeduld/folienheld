using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using static Folienheld.Look;

namespace Folienheld;

/// Sagt am PC ein einziges Mal, wo die App nach dem Schließen ist. Als Mitteilung von Windows ginge es leicht verloren: Bei „Nicht stören“ bliebe
/// sie stumm, und ein zweites Mal käme sie nicht.
sealed class TrayHint : Window
{
    public TrayHint(WindowIcon icon, Action<Window> place)
    {
        Title = "Folienheld läuft weiter";
        Icon = icon;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = CanMaximize = CanMinimize = ShowInTaskbar = ShowActivated = false;
        Topmost = true;   // Es kommt, wenn man woanders hinklickt, und läge sonst hinter dem Programm dort.
        this.Tint(BackgroundProperty, "Page");

        using var stream = typeof(TrayHint).Assembly.GetManifestResourceStream("Folienheld.ico")!;
        var picture = new Image { Source = new Bitmap(stream), Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Top };
        var text = new StackPanel
        {
            Spacing = 8, Children =
            {
                Text("Folienheld läuft unten rechts neben der Uhr weiter. Klick dort auf das Symbol, und alles klappt wieder auf."),
                Text("Kein Symbol zu sehen? Dann steckt es hinter dem kleinen Pfeil. Zieh es von dort neben die Uhr, und du siehst es immer.", 13, color: "Quiet")
            }
        };
        Grid.SetColumn(text, 1);
        var done = Look.Button("Verstanden", Close, main: true);
        (done.IsDefault, done.IsCancel, done.HorizontalAlignment) = (true, true, HorizontalAlignment.Right);
        Content = new StackPanel { Margin = new(16), Spacing = 14, Children = { new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 14, Children = { picture, text } }, done } };

        Opened += (_, _) => place(this);   // Die Größe steht erst jetzt fest.
    }
}
