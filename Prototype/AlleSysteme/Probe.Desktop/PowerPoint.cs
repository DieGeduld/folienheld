using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;

namespace Probe.Desktop;

/// Prüft auf Windows, ob sich PowerPoint steuern lässt wie am Mac. Jeder Schritt steht für sich, damit ein Fehler die übrigen nicht verdeckt.
/// Auf dem Mac nur übersetzt, nie ausgeführt.
[SupportedOSPlatform("windows")]
static class PowerPoint
{
    const string OwnDeck = "Folienheld-Test";

    /// `circle` lässt den Laserpunkt über der angegebenen Fläche kreisen und kehrt zurück, wenn er kurz in der Mitte ruht.
    /// `thenQuit` beendet PowerPoint danach ohne zu speichern, prüft deshalb nur eine eigene Testpräsentation (Name beginnt mit OwnDeck).
    public static void Test(Action<string> log, Func<PixelRect, Task> circle, bool thenQuit)
    {
        dynamic app = null!, deck = null!, view = null!;
        nint show = 0;
        var area = default(PixelRect);

        bool Step(string what, Func<string> action)
        {
            var since = Stopwatch.GetTimestamp();
            try
            {
                var result = action();
                log($"PowerPoint {what}: ✓ {result} ({Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms)");
                return true;
            }
            catch (Exception e)
            {
                log($"PowerPoint {what}: ✗ {e.GetBaseException().Message} (0x{e.HResult:X8})");
                return false;
            }
        }

        if (!Step("verbinden", () =>
            {
                // Office meldet sich erst an, wenn sein Fenster einmal den Fokus verloren hat. Deshalb bis zu 10 s lang versuchen.
                for (var i = 0; app is null && i < 100; i++)
                    if ((app = Running()!) is null) Thread.Sleep(100);
                if (app is null) throw new InvalidOperationException("PowerPoint läuft nicht. Bitte eine Testpräsentation öffnen.");
                return $"Version {app.Version}";
            })) return;
        if (!Step("Präsentation lesen", () =>
            {
                deck = app.ActivePresentation;
                if (thenQuit && (app.Presentations.Count != 1 || !((string)deck.Name).StartsWith(OwnDeck)))
                    throw new InvalidOperationException("Geöffnet ist nicht nur die eigene Testpräsentation. Nichts angefasst.");
                return $"{deck.Slides.Count} Folien";
            })) return;
        if (!Step("Show starten", () =>
            {
                view = deck.SlideShowSettings.Run().View;
                Thread.Sleep(1500);   // Einblenden abwarten
                return $"steht auf Folie {view.CurrentShowPosition}";
            })) return;
        Step("Show-Fenster finden", () =>
        {
            show = FindWindow("screenClass", null);
            if (show == 0 || !GetWindowRect(show, out var r)) throw new InvalidOperationException("Fenster nicht gefunden");
            area = new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            return $"{area.Width} × {area.Height}";
        });
        Step("direkt springen", () =>
        {
            int target = Math.Min(3, (int)deck.Slides.Count);
            view.GotoSlide(target);
            return $"gewünscht {target}, jetzt {view.CurrentShowPosition}";
        });
        Step("Aufbauschritt lesen", () => $"{view.GetClickIndex()} von {view.GetClickCount()}");
        Step("weiter und zurück", () => { view.Next(); int next = view.CurrentShowPosition; view.Previous(); return $"{next}, dann {view.CurrentShowPosition}"; });
        Step("schwarz und wieder an", () =>
        {
            view.State = 3;   // ppSlideShowBlackScreen
            Thread.Sleep(800);
            int black = view.State;
            view.State = 1;   // ppSlideShowRunning
            return $"Zustand {black}, dann {view.State}";
        });
        Step("Folienbild", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), $"folienheld-probe-{Guid.NewGuid():N}.jpg");
            try
            {
                deck.Slides.Item(1).Export(file, "JPG", 1280, 720);
                return $"{new FileInfo(file).Length / 1024} KB";
            }
            finally { File.Delete(file); }
        });
        Step("Laserpunkt über der Show", () =>
        {
            if (show == 0) throw new InvalidOperationException("ohne Show-Fenster nicht prüfbar");
            circle(area).Wait();
            var below = GetAncestor(WindowFromPoint(area.Center.X, area.Center.Y), 2);
            var color = ScreenColor(area.Center.X + area.Height / 130, area.Center.Y);   // zwischen weißem Kern und Rand des Punkts
            Thread.Sleep(1500);
            var after = ScreenColor(area.Center.X + area.Height / 130, area.Center.Y);
            return $"{(IsRed(color) && !IsRed(after) ? "sichtbar" : "NICHT sichtbar")} (Farbe {color:X6}, danach {after:X6}), "
                + (below == show ? "Klicks gehen an PowerPoint durch" : "Klicks gehen NICHT an PowerPoint durch");
        });
        Step("Show beenden", () => { view.Exit(); return ""; });
        if (thenQuit) Step("beenden", () => { deck.Saved = -1; app.Quit(); return ""; });
    }

    /// Farbe eines Bildpunkts, wie er auf dem Bildschirm steht, als RRGGBB.
    static int ScreenColor(int x, int y)
    {
        var screen = GetDC(0);
        var bgr = GetPixel(screen, x, y);
        ReleaseDC(0, screen);
        return (bgr & 0xFF) << 16 | bgr & 0xFF00 | bgr >> 16 & 0xFF;
    }

    static bool IsRed(int rgb) => rgb >> 16 > 200 && (rgb >> 8 & 0xFF) < 90 && (rgb & 0xFF) < 90;

    /// Hängt sich nur an ein laufendes PowerPoint. Ein neues Objekt zu erzeugen, würde es ungefragt starten.
    static object? Running() =>
        CLSIDFromProgID("PowerPoint.Application", out var id) == 0 && GetActiveObject(id, 0, out var app) == 0 ? app : null;

    struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("ole32", CharSet = CharSet.Unicode)] static extern int CLSIDFromProgID(string name, out Guid id);
    [DllImport("oleaut32")] static extern int GetActiveObject(in Guid id, nint reserved, [MarshalAs(UnmanagedType.IUnknown)] out object app);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindow(string windowClass, string? title);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] static extern nint WindowFromPoint(long point);
    [DllImport("user32")] static extern nint GetAncestor(nint window, uint kind);
    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint context);
    [DllImport("gdi32")] static extern int GetPixel(nint context, int x, int y);
    static nint WindowFromPoint(int x, int y) => WindowFromPoint((long)y << 32 | (uint)x);
}
