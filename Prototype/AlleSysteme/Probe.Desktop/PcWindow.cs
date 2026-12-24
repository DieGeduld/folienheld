using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Probe.Desktop;

/// Fenster am Rechner: Zustand, Ergebnis je Prüfung, Vorschau der Testfolie und Protokoll.
sealed class PcWindow : Window
{
    readonly Log log;
    readonly PcLink link;
    readonly Overlay overlay = new();
    readonly Task<byte[][]> deck = Task.Run(() => Enumerable.Range(1, Deck.Count).AsParallel().AsOrdered().Select(Deck.Slide).ToArray());
    readonly Dictionary<string, string> results = [];   // je Prüfung das letzte Ergebnis
    readonly TextBlock status = new() { FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly SelectableTextBlock summary = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
    readonly Image preview = new() { Height = 270, HorizontalAlignment = HorizontalAlignment.Left };
    Window? full;
    int slide = 1;
    bool routesTested;

    public PcWindow(Log log, IPAddress? typed, int? fullOn, bool testPowerPoint)
    {
        this.log = log;
        link = new PcLink(OperatingSystem.IsWindows() ? "Windows-PC" : "Mac", log.Add) { Typed = typed };
        Title = "Folienheld-Probe – Rechner";
        Width = 760;
        Height = 820;

        var address = new TextBox { PlaceholderText = "Adresse vom Handy, z. B. 192.168.1.23", Width = 280, Text = typed?.ToString() };
        var use = Button("Adresse verwenden", () =>
        {
            link.Typed = IPAddress.TryParse(address.Text?.Trim(), out var ip) ? ip : null;
            _ = link.TestRoutes();
        });
        var actions = new WrapPanel
        {
            ItemSpacing = 8, LineSpacing = 8,
            Children = { Button("Alle Wege prüfen", () => _ = link.TestRoutes()), Button("Testfolie im Vollbild", () => ShowFull(Screens.All.FirstOrDefault(s => !s.IsPrimary))), Button("Protokoll zeigen", ShowLog) }
        };
        if (OperatingSystem.IsWindows()) actions.Children.Add(Button("PowerPoint prüfen", () => TestPowerPoint()));
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new(20), Spacing = 14,
                Children = { status, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { address, use } }, actions, preview, summary }
            }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Add($"Absturz: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => log.Add($"Fehler im Hintergrund: {e.Exception.GetBaseException()}");
        log.Added += line => Dispatcher.UIThread.Post(() => Summarize(line));
        link.Changed += c => { if (c is not null) Connected(c); Dispatcher.UIThread.Post(() => { if (c is null) overlay.Remove(); ShowStatus(); }); };
        Closed += (_, _) => { overlay.Close(); full?.Close(); };
        log.Add($"System: {RuntimeInformation.OSDescription}{(OperatingSystem.IsWindows() ? IsAdmin() ? ", Konto mit Adminrechten" : ", Konto ohne Adminrechte" : "")}");
        log.Add("Eigene Adresse: " + string.Join(", ", Finder.Networks().Select(n => $"{n.Address} (Gateway {n.Gateway?.ToString() ?? "keins"})")));
        log.Add("Bildschirme: " + string.Join(", ", Screens.All.Select(s => $"{s.Bounds.Width} × {s.Bounds.Height} bei {s.Scaling * 100:0} %{(s.IsPrimary ? " (Hauptbildschirm)" : "")}")));
        if (fullOn is { } n) Opened += (_, _) => ShowFull(Screens.All[Math.Min(n, Screens.All.Count - 1)]);
        if (testPowerPoint && OperatingSystem.IsWindows()) Opened += (_, _) => TestPowerPoint(thenQuit: true);
        if (!OperatingSystem.IsWindows())
        {
            BrowserTest.Start(log.Add);
            log.Add("Browser-Adresse: " + string.Join(" oder ", Finder.Networks().Select(n => $"http://{n.Address}:{BrowserTest.Port}")));
        }
        new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => ShowStatus()).Start();
        ShowStatus();
        _ = ShowSlide();
        _ = Task.Run(() => link.Run());
    }

    static Button Button(string text, Action action)
    {
        var b = new Button { Content = text };
        b.Click += (_, _) => action();
        return b;
    }

    void ShowStatus() => status.Text = link.Current is { } c
        ? $"Verbunden mit {c.Peer} – Laufzeit {(double.IsNaN(c.RoundTrip) ? "…" : $"{c.RoundTrip:0}")} ms – {link.Drops} Abbrüche"
        : $"Sucht das Handy … ({link.Drops} Abbrüche)";

    /// Protokollzeilen haben die Form „Uhrzeit  Prüfung: Ergebnis“. Angezeigt wird je Prüfung nur das letzte Ergebnis.
    void Summarize(string line)
    {
        var parts = line[14..].Split(": ", 2);
        results[parts.Length == 2 ? parts[0] : "Zuletzt"] = parts[^1];
        summary.Text = string.Join("\n", results.Select(r => $"{r.Key}: {r.Value}"));
    }

    /// Kommt auf einem Hintergrund-Thread an.
    void Connected(Connection c)
    {
        var shown = 0;
        long started = 0, bytes = 0;
        c.Received += (kind, body) =>
        {
            switch (kind)
            {
                case Kind.Laser when body.Length == 16:
                    c.Send(Kind.LaserEcho, body.AsSpan(0, 8));   // zuerst antworten, damit nur das Netz gemessen wird
                    float x = BinaryPrimitives.ReadSingleBigEndian(body.AsSpan(8)), y = BinaryPrimitives.ReadSingleBigEndian(body.AsSpan(12));
                    if (x is >= 0 and <= 1 && y is >= 0 and <= 1) Dispatcher.UIThread.Post(() => overlay.MoveTo(x, y, Area()));
                    else Dispatcher.UIThread.Post(overlay.Remove);   // Finger neben der Folie
                    break;
                case Kind.LaserUp:
                    Dispatcher.UIThread.Post(overlay.Remove);
                    break;
                case Kind.Command when body.Length == 1:
                    Dispatcher.UIThread.Post(() => { slide = Math.Clamp(slide + (body[0] == 1 ? -1 : 1), 1, Deck.Count); _ = ShowSlide(); });
                    break;
                case Kind.ImageShown when ++shown == Deck.Count:
                    log.Add($"Folien laden: {Deck.Count} Bilder, {bytes / 1024} KB in {Stopwatch.GetElapsedTime(started).TotalSeconds:0.00} s");
                    break;
                case Kind.Report when body.Length < 400:
                    log.Add(new string(Encoding.UTF8.GetString(body).Where(ch => !char.IsControl(ch)).ToArray()));
                    break;
            }
        };
        _ = SendDeck();
        if (!routesTested) { routesTested = true; _ = link.TestRoutes(); }

        async Task SendDeck()
        {
            var slides = await deck;
            started = Stopwatch.GetTimestamp();
            var first = slide;
            foreach (var n in Enumerable.Range(1, Deck.Count).OrderBy(n => n != first))   // die aktuelle Folie zuerst
            {
                bytes += slides[n - 1].Length;
                c.Send(Kind.Image, [.. Connection.Now(), (byte)n, .. slides[n - 1]]);
                if (n == first) c.Send(Kind.Slide, (byte)n);
            }
        }
    }

    async Task ShowSlide()
    {
        link.Current?.Send(Kind.Slide, (byte)slide);
        var image = new Bitmap(new MemoryStream((await deck)[slide - 1]));
        preview.Source = image;
        if (full?.Content is Image i) i.Source = image;
    }

    /// Wo der Laserpunkt erscheint: auf der Vollbild-Testfolie, sonst auf der Vorschau. Beide Ecken umrechnen statt mit RenderScaling
    /// malzunehmen: Bildschirmkoordinaten sind auf dem Mac Punkte, auf Windows Bildpunkte.
    PixelRect Area()
    {
        Visual target = full is { IsVisible: true } ? full : preview;
        return new PixelRect(target.PointToScreen(default), target.PointToScreen(new Point(target.Bounds.Width, target.Bounds.Height)));
    }

    /// Der Knopf nimmt den zweiten Bildschirm, falls einer da ist: im Unterricht der Beamer.
    void ShowFull(Screen? on)
    {
        if (full is not null) { full.Close(); return; }
        full = new Window { Title = "Testfolie (Esc schließt)", Background = Brushes.Black, Content = new Image { Source = preview.Source } };
        if (on is not null) full.Position = on.Bounds.Position;
        full.KeyDown += (_, e) => { if (e.Key == Key.Escape) full?.Close(); };
        full.Closed += (_, _) => full = null;
        full.Show();
        full.WindowState = WindowState.FullScreen;
    }

    void ShowLog() => Process.Start(OperatingSystem.IsWindows()
        ? new ProcessStartInfo("explorer.exe", $"/select,\"{log.File}\"")
        : new ProcessStartInfo("open", ["-R", log.File]));

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    void TestPowerPoint(bool thenQuit = false)
    {
        var thread = new Thread(() =>
        {
            PowerPoint.Test(log.Add, area => Dispatcher.UIThread.InvokeAsync(() => Circle(area)), thenQuit);
            if (thenQuit) Dispatcher.UIThread.Post(Close);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    async Task Circle(PixelRect area)
    {
        for (var i = 0; i < 90; i++)
        {
            overlay.MoveTo(0.5 + 0.3 * Math.Cos(i * Math.PI / 22.5), 0.5 + 0.3 * Math.Sin(i * Math.PI / 22.5), area);
            await Task.Delay(33);
        }
        overlay.MoveTo(0.5, 0.5, area);   // ruht in der Mitte, bis er nach 1 s von selbst verschwindet
        await Task.Delay(300);
    }

    /// Auch ein Adminkonto, dessen Programme ohne erhöhte Rechte laufen, zählt hier als Adminkonto (Gruppe S-1-5-32-544).
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static bool IsAdmin()
    {
        using var me = WindowsIdentity.GetCurrent();
        return me.Claims.Any(c => c.Value == "S-1-5-32-544");
    }
}
