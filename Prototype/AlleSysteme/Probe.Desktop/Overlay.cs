using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Probe.Desktop;

/// Laserpunkt am Rechner: randloses, durchsichtiges Fenster über allem, auch über PowerPoints Vollbild. Klicks gehen hindurch.
sealed class Overlay : Window
{
    /// Gleitzeit wie in der jetzigen Mac-App: etwas länger als der Sendetakt (33 ms), damit der Punkt nicht springt.
    static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(50), Expiry = TimeSpan.FromSeconds(1);
    readonly Dot dot = new();
    Point? from, to;
    long since;
    bool running;

    public Overlay()
    {
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Content = dot;
    }

    /// `x`, `y`: 0 bis 1 im Folienbild. `area`: Fläche auf dem Bildschirm in Bildpunkten, in der die Folie (16:9) mittig steht.
    public void MoveTo(double x, double y, PixelRect area)
    {
        if (Screens.ScreenFromPoint(area.Center) is not { } screen) return;
        if (Position != area.Position) Position = area.Position;
        Width = area.Width / screen.Scaling;
        Height = area.Height / screen.Scaling;
        var unit = Math.Min(Width / 16, Height / 9);
        from = Shown();
        to = new Point(Width / 2 + (x - 0.5) * 16 * unit, Height / 2 + (y - 0.5) * 9 * unit);
        since = Stopwatch.GetTimestamp();
        dot.Radius = Math.Max(4, 9 * unit * 0.011);
        if (!IsVisible) { Show(); PassClicksThrough(); }
        if (!running) { running = true; RequestAnimationFrame(Step); }
    }

    void Step(TimeSpan _)
    {
        if (to is null || Stopwatch.GetElapsedTime(since) > Expiry) { Remove(); return; }   // nichts mehr gekommen: Punkt nie stehen lassen
        dot.At = Shown();
        dot.InvalidateVisual();
        RequestAnimationFrame(Step);
    }

    Point? Shown()
    {
        if (from is not { } a || to is not { } b) return to;
        return a + (b - a) * Math.Min(1, Stopwatch.GetElapsedTime(since) / Glide);
    }

    public void Remove()
    {
        from = to = null;
        running = false;
        if (IsVisible) Hide();
    }

    void PassClicksThrough()
    {
        if (TryGetPlatformHandle() is not { } handle) return;
        if (OperatingSystem.IsWindows())
        {
            const int ExtendedStyle = -20;
            const nint Transparent = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoActivate = 0x8000000;
            SetWindowLongPtr(handle.Handle, ExtendedStyle, GetWindowLongPtr(handle.Handle, ExtendedStyle) | Transparent | ToolWindow | Layered | NoActivate);
            SetLayeredWindowAttributes(handle.Handle, 0, 255, 2);
            SetWindowPos(handle.Handle, -1, 0, 0, 0, 0, 0x13);   // vor alle Fenster, auch vor ein später geöffnetes PowerPoint; nicht aktivieren
        }
        else if (OperatingSystem.IsMacOS())
        {
            // Wie PointerOverlay in der jetzigen Mac-App: über PowerPoints Show und auf allen Spaces
            Send(handle.Handle, sel_registerName("setIgnoresMouseEvents:"), 1);
            Send(handle.Handle, sel_registerName("setLevel:"), 1000);
            Send(handle.Handle, sel_registerName("setCollectionBehavior:"), 1 | 1 << 4 | 1 << 6 | 1 << 8);
        }
    }

    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("/usr/lib/libobjc.dylib")] static extern nint sel_registerName(string name);
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] static extern void Send(nint target, nint selector, nint value);

    sealed class Dot : Control
    {
        public Point? At;
        public double Radius = 10;

        public override void Render(DrawingContext g)
        {
            if (At is not { } p) return;
            foreach (var (scale, alpha) in new[] { (2.4, 0.15), (1.6, 0.3), (1.0, 1.0) })
                g.DrawEllipse(new SolidColorBrush(Colors.Red, alpha), null, p, Radius * scale, Radius * scale);
            g.DrawEllipse(new SolidColorBrush(Colors.White, 0.8), null, p, Radius * 0.35, Radius * 0.35);
        }
    }
}
