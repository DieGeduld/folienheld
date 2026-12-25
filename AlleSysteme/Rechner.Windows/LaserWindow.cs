using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Folienheld;

/// Laserpunkt über der laufenden Show: ein kleines durchsichtiges Fenster, das sich bewegt. Klicks gehen hindurch.
/// Aussehen, Größe, Gleiten und Verschwinden wie in der jetzigen Mac-App (PointerOverlay.swift).
sealed class LaserWindow
{
    /// Etwas länger als der Sendetakt des Handys (33 ms), damit der Punkt nicht springt
    static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(50);
    static readonly TimeSpan Expiry = TimeSpan.FromSeconds(1);

    readonly record struct Aim(double X, double Y, double Aspect, string Color, double Size);

    readonly Lock gate = new();
    readonly AutoResetEvent wake = new(false);
    Aim? aim;
    (double X, double Y) from;
    long since;

    public LaserWindow() => new Thread(Run) { IsBackground = true, Name = "Laserpunkt", Priority = ThreadPriority.AboveNormal }.Start();

    /// Fenster der laufenden Show, 0 wenn keine läuft. Mit Referentenansicht ist es das am Beamer.
    public static nint Show => FindWindow("screenClass", null);

    public void Point(double x, double y, double aspect, string color, double size)
    {
        lock (gate)
        {
            from = Now() ?? (x, y);
            aim = new(x, y, aspect, color, size);
            since = Stopwatch.GetTimestamp();
        }
        wake.Set();
    }

    public void Off() { lock (gate) aim = null; }

    /// Wo der Punkt jetzt steht. null: losgelassen, oder es kommt nichts mehr, denn stehen bleiben darf er nie.
    (double X, double Y)? Now()
    {
        if (aim is not { } to || Stopwatch.GetElapsedTime(since) is var age && age > Expiry) return null;
        var part = Math.Min(1, age / Glide);
        return (from.X + (to.X - from.X) * part, from.Y + (to.Y - from.Y) * part);
    }

    void Run()
    {
        while (true)
        {
            wake.WaitOne();
            nint window = 0;
            var drawn = default((int, string));
            while (Spot() is var (x, y, radius, color))
            {
                // Nur so lange es den Punkt gibt: Ein Fenster, das keine Nachrichten abholt, hielte andere Programme auf.
                if (window == 0) window = CreateWindowEx(Layered | ClicksThrough | ToolWindow | NoActivate | TopMost, "Static", null, Popup, 0, 0, 0, 0, 0, 0, 0, 0);
                if (drawn != (radius, color)) Draw(window, drawn = (radius, color));
                var half = Half(radius);
                SetWindowPos(window, -1, (int)Math.Round(x) - half, (int)Math.Round(y) - half, 0, 0, KeepSize | KeepFocus | Visible);   // jedes Mal ganz nach vorn, auch vor eine eben gestartete Show
                while (PeekMessage(out var message, 0, 0, 0, 1)) DispatchMessage(message);
                if (DwmFlush() != 0) Thread.Sleep(8);   // einmal je Bild, das der Bildschirm zeigt
            }
            if (window != 0) DestroyWindow(window);
        }
    }

    /// Mitte und Radius in Bildpunkten. Die Folie steht mittig im Fenster der Show, oben und unten oder links und rechts kann Rand sein.
    (double X, double Y, int Radius, string Color)? Spot()
    {
        lock (gate)
        {
            if (Now() is not var (x, y) || aim is not { } a || !GetWindowRect(Show, out var r)) return null;
            double width = r.Right - r.Left, height = r.Bottom - r.Top;
            var slide = Math.Min(height, width / a.Aspect);
            return (r.Left + width / 2 + (x - 0.5) * slide * a.Aspect, r.Top + height / 2 + (y - 0.5) * slide, Math.Max(3, (int)Math.Round(slide * 0.011 * a.Size)), a.Color);
        }
    }

    static int Half(int radius) => (int)Math.Ceiling(radius * 2.4) + 1;

    static void Draw(nint window, (int Radius, string Color) dot)
    {
        var half = Half(dot.Radius);
        var side = 2 * half + 1;
        var code = int.Parse(dot.Color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        (double Red, double Green, double Blue) color = (code >> 16 & 255, code >> 8 & 255, code & 255), white = (255, 255, 255);
        var pixels = new int[side * side];
        for (var i = 0; i < pixels.Length; i++)
        {
            var away = Math.Sqrt(Math.Pow(i % side - half, 2) + Math.Pow(i / side - half, 2));
            double alpha = 0, red = 0, green = 0, blue = 0;
            foreach (var (scale, strength, paint) in new[] { (2.4, 0.15, color), (1.6, 0.3, color), (1.0, 1.0, color), (0.35, 0.8, white) })
            {
                var cover = strength * Math.Clamp(dot.Radius * scale - away + 0.5, 0, 1);   // weicher Rand
                (alpha, red, green, blue) = (cover + alpha * (1 - cover), Mix(paint.Item1, red), Mix(paint.Item2, green), Mix(paint.Item3, blue));
                double Mix(double above, double below) => above * cover + below * (1 - cover);
            }
            pixels[i] = (int)Math.Round(alpha * 255) << 24 | (int)Math.Round(red) << 16 | (int)Math.Round(green) << 8 | (int)Math.Round(blue);
        }

        var context = CreateCompatibleDC(0);
        var info = new BitmapInfo { Size = 40, Width = side, Height = -side, Planes = 1, Bits = 32 };   // negativ: von oben nach unten
        var bitmap = CreateDIBSection(context, info, 0, out var data, 0, 0);
        Marshal.Copy(pixels, 0, data, pixels.Length);
        var before = SelectObject(context, bitmap);
        UpdateLayeredWindow(window, 0, 0, new Pair(side, side), context, new Pair(0, 0), 0, 0x01FF0000, 2);   // jeder Bildpunkt mit eigener Deckkraft
        SelectObject(context, before);
        DeleteObject(bitmap);
        DeleteDC(context);
    }

    const uint TopMost = 0x8, ClicksThrough = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoActivate = 0x8000000, Popup = 0x80000000;
    const uint KeepSize = 0x1, KeepFocus = 0x10, Visible = 0x40;

    readonly record struct Pair(int X, int Y);
    struct Rect { public int Left, Top, Right, Bottom; }
    struct Message { public nint Window; public uint Kind; public nint A, B; public uint Time; public Pair At; }
    [StructLayout(LayoutKind.Sequential, Size = 44)] struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; }   // der Rest bleibt 0

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindow(string windowClass, string? title);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(uint more, string windowClass, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);
    [DllImport("user32")] static extern bool DestroyWindow(nint window);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PeekMessage(out Message message, nint window, uint first, uint last, uint remove);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint DispatchMessage(in Message message);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(nint window, nint screen, nint at, in Pair size, nint context, in Pair start, uint key, in uint blend, uint flags);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint context);
    [DllImport("gdi32")] static extern bool DeleteDC(nint context);
    [DllImport("gdi32")] static extern nint CreateDIBSection(nint context, in BitmapInfo info, uint usage, out nint data, nint section, uint offset);
    [DllImport("gdi32")] static extern nint SelectObject(nint context, nint thing);
    [DllImport("gdi32")] static extern bool DeleteObject(nint thing);
}
