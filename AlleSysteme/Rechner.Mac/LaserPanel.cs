using System.Diagnostics;
using AppKit;
using CoreAnimation;
using CoreGraphics;
using Foundation;

namespace Folienheld;

/// Laserpunkt über der laufenden Show: ein durchsichtiges Fenster über dem ganzen Bildschirm. Klicks gehen hindurch.
/// Aussehen, Größe, Gleiten und Verschwinden wie unter Windows (LaserWindow). Nur auf dem ersten Thread benutzen.
sealed class LaserPanel
{
    /// Etwas länger als der Sendetakt des Handys (33 ms), damit der Punkt nicht springt
    const double Glide = 0.05;
    static readonly TimeSpan Expiry = TimeSpan.FromSeconds(1);

    readonly NSPanel panel = new(default, NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
    {
        IsOpaque = false, BackgroundColor = NSColor.Clear, HasShadow = false, IgnoresMouseEvents = true,
        Level = NSWindowLevel.ScreenSaver,   // über dem Fenster der Show
        CollectionBehavior = NSWindowCollectionBehavior.CanJoinAllSpaces | NSWindowCollectionBehavior.FullScreenAuxiliary | NSWindowCollectionBehavior.Stationary | NSWindowCollectionBehavior.IgnoresCycle
    };
    readonly CALayer dot = new();
    readonly Timer expiry;
    (double Radius, string Color) drawn;
    long since;

    public LaserPanel()
    {
        panel.ContentView!.WantsLayer = true;
        panel.ContentView.Layer!.AddSublayer(dot);
        expiry = new(_ => NSApplication.SharedApplication.BeginInvokeOnMainThread(() => { if (Stopwatch.GetElapsedTime(since) >= Expiry) Off(); }));
    }

    public void Point(Stage stage, double x, double y, double aspect, string color, double size)
    {
        // Die Show zählt vom Hauptbildschirm aus nach unten, die Fenster von macOS nach oben.
        var middle = new CGPoint((stage.Left + stage.Right) / 2, NSScreen.Screens[0].Frame.Height - (stage.Top + stage.Bottom) / 2);
        if ((NSScreen.Screens.FirstOrDefault(s => s.Frame.Contains(middle)) ?? NSScreen.MainScreen)?.Frame is not { } screen) return;
        var slide = Math.Min(screen.Height, screen.Width / aspect);
        var to = new CGPoint(screen.Width / 2 + (x - 0.5) * slide * aspect, screen.Height / 2 - (y - 0.5) * slide);

        CATransaction.Begin();
        CATransaction.DisableActions = true;
        if (panel.Frame != screen) panel.SetFrame(screen, false);
        if (drawn != (Math.Max(3, slide * 0.011 * size), color)) Draw(drawn = (Math.Max(3, slide * 0.011 * size), color));
        if (panel.IsVisible)
        {
            var glide = CABasicAnimation.FromKeyPath("position");
            (glide.From, glide.To, glide.Duration) = (NSValue.FromCGPoint((dot.PresentationLayer ?? dot).Position), NSValue.FromCGPoint(to), Glide);
            glide.TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.Linear);
            dot.AddAnimation(glide, "gleiten");
        }
        dot.Position = to;
        CATransaction.Commit();
        if (!panel.IsVisible) panel.OrderFrontRegardless();
        since = Stopwatch.GetTimestamp();
        expiry.Change(Expiry, Timeout.InfiniteTimeSpan);   // Stehen bleiben darf er nie, auch wenn die Verbindung abreißt.
    }

    public void Off() => panel.OrderOut(null);

    void Draw((double Radius, string Color) look)
    {
        var code = Convert.ToInt32(look.Color[1..], 16);
        var color = NSColor.FromSrgb((code >> 16 & 255) / 255f, (code >> 8 & 255) / 255f, (code & 255) / 255f, 1);
        dot.Sublayers = [.. new[] { (2.4, 0.15f, color), (1.6, 0.3f, color), (1.0, 1f, color), (0.35, 0.8f, NSColor.White) }.Select(c =>
        {
            var (scale, strength, paint) = c;
            var radius = look.Radius * scale;
            return new CALayer { Frame = new(-radius, -radius, 2 * radius, 2 * radius), CornerRadius = (nfloat)radius, BackgroundColor = paint.CGColor, Opacity = strength };
        })];
    }
}
