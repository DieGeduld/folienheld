using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Probe;

/// Bildschirm des Handys: Verbindung, Folie mit Laserpointer, Zurück und Weiter, darunter die Messwerte.
public sealed class PhoneView : UserControl
{
    /// Setzt das jeweilige System: kurzes Vibrieren beim Einschalten des Laserpointers und Name ohne Personenbezug.
    public static Action Haptic = () => { };
    public static string Device = "Handy";
    /// Startet Wege neben dem WLAN, falls das System welche hat.
    public static Action<PhoneLink> Radio = _ => { };

    readonly PhoneLink link = new(Device);
    readonly LaserPad pad = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock status = new() { FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock details = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    readonly Dictionary<byte, Bitmap> slides = [];
    readonly List<double> echoes = [];
    Func<TimeSpan>? opened = SinceLaunch;   // seit dem letzten Öffnen; null, sobald gemeldet
    string opening = "Kaltstart der App";
    double ready;   // s vom Öffnen, bis das Handy auf den Rechner wartet
    bool measured, measuring;

    public PhoneView()
    {
        var back = Big("‹", 1);
        var next = Big("›", 0);
        Grid.SetColumn(next, 1);
        var measure = new Button { Content = "Laserpointer 3 s messen" };
        measure.Click += (_, _) => _ = Measure();
        var buttons = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12, Height = 96, Children = { back, next } };
        var top = new StackPanel { Spacing = 4, Margin = new(0, 0, 0, 10), Children = { status } };
        var bottom = new StackPanel { Spacing = 10, Margin = new(0, 10, 0, 0), Children = { details, measure, buttons } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Margin = new(16), Children = { top, bottom, pad } };

        pad.Moved += SendLaser;
        pad.Activated += () => { lock (echoes) echoes.Clear(); Haptic(); };
        pad.Lifted += () => { link.Current?.Send(Kind.LaserUp); _ = Report("Laserpointer mit Finger"); };
        link.Changed += c => { if (c is not null) c.Received += Receive; Dispatcher.UIThread.Post(() => Connected(c)); };
        link.Failed += text => Dispatcher.UIThread.Post(() => details.Text = text);
        // Nicht beim nachgestellten Handy (--rolle handy): Der Mac meldet „im Hintergrund“ schon, wenn ein anderes Fenster nach vorn kommt.
        if ((OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()) && Application.Current?.TryGetFeature<IActivatableLifetime>() is { } life)
        {
            // iOS meldet sich auch beim ersten Start; ein zweites Start() kappte dann eine frische Verbindung.
            life.Activated += (_, e) => { if (e.Kind == ActivationKind.Background && !link.Running) { var now = Stopwatch.GetTimestamp(); opened = () => Stopwatch.GetElapsedTime(now); opening = "Rückkehr in die App"; link.Start(); ready = opened().TotalSeconds; } };
            life.Deactivated += (_, e) => { if (e.Kind == ActivationKind.Background) link.Stop("App im Hintergrund"); };   // sofort melden statt 4 s Stille
        }
        Connected(null);
        link.Start();
        ready = opened().TotalSeconds;
        Radio(link);
    }

    Button Big(string text, int previous)
    {
        var b = new Button
        {
            Content = text, FontSize = 48, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };
        b.Classes.Add("accent");
        b.Click += (_, _) => link.Current?.Send(Kind.Command, (byte)previous);
        return b;
    }

    void Connected(Connection? c)
    {
        if (c is null)
        {
            pad.Release();   // sonst liefe der Punkt nach der Neuverbindung an alter Stelle weiter
            string own;
            try { own = string.Join(" oder ", Finder.Networks().Select(n => n.Address)); }
            catch (Exception e) { own = $"unbekannt ({e.Message})"; }
            status.Text = $"Wartet auf den Rechner …\nAdresse dieses Handys: {own}";
            return;
        }
        status.Text = $"Verbunden mit {c.Peer}";
        if (opened is not null) c.Send(Kind.Report, Encoding.UTF8.GetBytes($"{opening}: bereit nach {ready:0.00} s, verbunden nach {opened().TotalSeconds:0.00} s"));
        opened = null;
        if (!measured) { measured = true; _ = Measure(); }
    }

    /// Kommt auf einem Hintergrund-Thread an.
    void Receive(Kind kind, byte[] body)
    {
        switch (kind)
        {
            case Kind.LaserEcho when body.Length == 8:
                var ms = Connection.Since(body);
                lock (echoes) echoes.Add(ms);
                break;
            case Kind.Image when body.Length > 9:   // Zeitstempel, Foliennummer, JPEG
                var bitmap = new Bitmap(new MemoryStream(body, 9, body.Length - 9));
                Dispatcher.UIThread.Post(() => { slides[body[8]] = bitmap; link.Current?.Send(Kind.ImageShown, body.AsSpan(0, 9)); });
                break;
            case Kind.Command:   // der Rechner bittet um eine neue Messung
                Dispatcher.UIThread.Post(() => _ = Measure());
                break;
            case Kind.Slide when body.Length == 1:
                Dispatcher.UIThread.Post(() => pad.Slide = slides.GetValueOrDefault(body[0]));
                break;
        }
    }

    void SendLaser(double x, double y)
    {
        var body = new byte[16];
        Connection.Now().CopyTo(body, 0);
        BinaryPrimitives.WriteSingleBigEndian(body.AsSpan(8), (float)x);
        BinaryPrimitives.WriteSingleBigEndian(body.AsSpan(12), (float)y);
        link.Current?.Send(Kind.Laser, body);
    }

    /// Lässt den Punkt 3 s im Kreis laufen. So entsteht in jedem Netz ohne Zutun ein vergleichbarer Messwert.
    async Task Measure()
    {
        if (measuring) return;
        measuring = true;
        await Task.Delay(1500);   // erst die Folienbilder laden lassen
        lock (echoes) echoes.Clear();
        for (var i = 0; i < 90 && link.Current is not null; i++)
        {
            SendLaser(0.5 + 0.3 * Math.Cos(i * Math.PI / 22.5), 0.5 + 0.3 * Math.Sin(i * Math.PI / 22.5));
            await Task.Delay(33);
        }
        link.Current?.Send(Kind.LaserUp);
        await Report("Laserpointer gemessen");
        measuring = false;
    }

    /// Zeit seit dem Start des Prozesses. Schließt so auch ein, was .NET und Avalonia zum Starten brauchen.
    static TimeSpan SinceLaunch()
    {
        if (!OperatingSystem.IsIOS() && !OperatingSystem.IsMacOS()) return TimeSpan.Zero;
        var info = new byte[1024];   // kinfo_proc beginnt mit der Startzeit: Sekunden (8 Byte), Mikrosekunden (4 Byte)
        nint size = info.Length;
        if (sysctl([1, 14, 1, Environment.ProcessId], 4, info, ref size, 0, 0) != 0) return TimeSpan.Zero;   // CTL_KERN, KERN_PROC, KERN_PROC_PID
        return DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(BitConverter.ToInt64(info, 0)).AddMicroseconds(BitConverter.ToInt32(info, 8));
    }

    [DllImport("/usr/lib/libSystem.dylib")]
    static extern int sysctl(int[] name, uint count, byte[] info, ref nint size, nint set, nint setSize);

    async Task Report(string what)
    {
        await Task.Delay(300);   // letzte Antworten abwarten
        double[] sorted;
        lock (echoes) sorted = [.. echoes.Order()];
        if (sorted.Length == 0) return;
        var text = $"{what}: hin und zurück meist {sorted[sorted.Length / 2]:0} ms, selten über {sorted[sorted.Length * 95 / 100]:0} ms, höchstens {sorted[^1]:0} ms ({sorted.Length} Punkte)";
        details.Text = text;
        link.Current?.Send(Kind.Report, Encoding.UTF8.GetBytes(text));
    }
}
