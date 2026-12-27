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
    public TrayHint(WindowIcon icon)
    {
        Title = "Folienheld läuft weiter";
        Icon = icon;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = CanMaximize = CanMinimize = ShowInTaskbar = false;
        this.Tint(BackgroundProperty, "Page");

        using var stream = typeof(TrayHint).Assembly.GetManifestResourceStream("Folienheld.ico")!;
        var picture = new Image { Source = new Bitmap(stream), Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Top };
        var text = new StackPanel
        {
            Spacing = 8, Children =
            {
                Text("Folienheld läuft jetzt unten rechts neben der Uhr weiter. Klick dort auf das Symbol, und das Fenster ist wieder da."),
                Text("Kein Symbol zu sehen? Dann steckt es hinter dem kleinen Pfeil. Zieh es von dort neben die Uhr, und du siehst es immer.", 13, color: "Quiet")
            }
        };
        Grid.SetColumn(text, 1);
        var done = Look.Button("Verstanden", Close, main: true);
        (done.IsDefault, done.IsCancel, done.HorizontalAlignment) = (true, true, HorizontalAlignment.Right);
        Content = new StackPanel { Margin = new(16), Spacing = 14, Children = { new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 14, Children = { picture, text } }, done } };

        // Gleich über die Uhr. Die Größe steht erst jetzt fest, und die Leiste kann auch oben oder an der Seite liegen.
        Opened += (_, _) =>
        {
            if (Screens.Primary is not { } screen) return;
            var size = PixelSize.FromSize(FrameSize ?? ClientSize, screen.Scaling);
            Position = screen.WorkingArea.BottomRight - new PixelPoint(size.Width, size.Height) - PixelPoint.FromPoint(new(12, 12), screen.Scaling);
        };
    }
}
