#if WINDOWS
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Folienheld.Pruefung;

/// Was es nur unter Windows gibt. Läuft bei GitHub; am Rechner des Benutzers steht PowerPoint womöglich offen, dort deshalb nicht.
static partial class Checks
{
    const string PowerPointId = "91493441-5A91-11CF-8700-00AA0060263B";   // Kennung des echten PowerPoint

    /// Der zweite Prozess: spielt PowerPoint und meldet sich bei Windows an, wie es das echte tut.
    static int PlayPowerPoint()
    {
        var office = new FakePowerPoint();
        office.Open("Planeten.pptx", @"C:\Schule\", Five());
        if (RegisterActiveObject(office, new Guid(PowerPointId), 0, out var registration) != 0) return 1;
        Console.WriteLine("bereit");
        while (Console.ReadLine() is { } order)
        {
            if (order == "beschäftigt") office.Refusals = 5;
            if (order == "zu") break;
            Console.WriteLine("ja");
        }
        // Wie das echte PowerPoint: Es endet erst, wenn niemand mehr einen Verweis darauf hält.
        RevokeActiveObject(registration, 0);
        int held;
        var since = Stopwatch.GetTimestamp();
        while ((held = Marshal.Release(Marshal.GetIUnknownForObject(office))) > 0 && Stopwatch.GetElapsedTime(since).TotalSeconds < 3) Thread.Sleep(20);
        Console.WriteLine(held == 0 ? "frei" : $"festgehalten ({held})");
        return 0;
    }

    static async Task Office()
    {
        var desktop = new WindowsDesktop();
        if (CLSIDFromProgID("PowerPoint.Application", out _) == 0)
        {
            Check("PowerPoint ist hier wirklich installiert, die Nachbildung bleibt aus", true);
            return;
        }
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\PowerPoint.Application\CLSID")) key.SetValue("", $"{{{PowerPointId}}}");
        var ppt = desktop.PowerPoint;
        Equal("COM: PowerPoint läuft nicht", (await ppt.Look()).Phase, Phase.NoPowerPoint);
        using var other = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--powerpoint") { RedirectStandardInput = true, RedirectStandardOutput = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8 })!;
        try
        {
            Equal("COM: Nachbildung meldet sich an", await other.StandardOutput.ReadLineAsync(), "bereit");
            var glance = await ppt.Look();
            Check("COM: Präsentation gelesen", glance is { Phase: Phase.Editing, Title: "Planeten.pptx", Total: 5, Open: ["Planeten.pptx"], Saved: { Length: > 10 } }, glance.ToString());
            var (slides, aspect, _, _) = await ppt.Read(glance.File);
            Check("COM: ausgeblendete Folie und Seitenverhältnis", slides.Hidden.SequenceEqual([false, false, true, false, false]) && Math.Abs(aspect - 16.0 / 9) < 0.01);
            Equal("COM: Notizen", await ppt.Notes(glance.File, 1), "Eins:\nBegrüßen\nund Heft");
            Equal("COM: Folienbild", Encoding.UTF8.GetString(await ppt.Picture(glance.File, 5, 640, aspect)), "JPG 5 640x360");
            await ppt.Perform(new StartShow(), TimeSpan.FromSeconds(1));
            await ppt.Perform(new Next(), TimeSpan.FromSeconds(1));
            await ppt.Perform(new Next(), TimeSpan.FromSeconds(1));
            glance = await ppt.Look();
            Check("COM: Show läuft", glance is { Phase: Phase.Showing, Position: 2, Step: 1, Steps: 2, Black: false }, glance.ToString());
            await ppt.Perform(new Black(true), TimeSpan.FromSeconds(1));
            Check("COM: schwarz", (await ppt.Look()).Black);
            await other.StandardInput.WriteLineAsync("beschäftigt");
            await other.StandardOutput.ReadLineAsync();
            await ppt.Perform(new GoTo(5), TimeSpan.FromSeconds(2));
            Equal("COM: beschäftigt, dann klappt es", (await ppt.Look()).Position, 5);
            await ppt.Perform(new EndShow(), TimeSpan.FromSeconds(1));
            Equal("COM: Show beendet", (await ppt.Look()).Phase, Phase.Editing);
            var since = Stopwatch.GetTimestamp();
            for (var i = 0; i < 20; i++) await ppt.Look();
            Check("COM: ein Blick auf den Stand dauert unter 50 ms", Stopwatch.GetElapsedTime(since).TotalMilliseconds < 1000, $"{Stopwatch.GetElapsedTime(since).TotalMilliseconds / 20:0.0} ms");
            await other.StandardInput.WriteLineAsync("zu");
            Equal("COM: nichts hält das Programm fest", await other.StandardOutput.ReadLineAsync(), "frei");
            other.WaitForExit(5000);
            Equal("COM: danach läuft es nicht mehr", (await ppt.Look()).Phase, Phase.NoPowerPoint);
            Check("COM: ohne sichtbares Fenster nicht mehr anhängen", WindowsDesktop.Running(idle: true) is null);
        }
        finally
        {
            if (!other.HasExited) other.Kill();
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\PowerPoint.Application");
        }
    }

    static async Task Point()
    {
        // Ein Fenster, wie es die Show hat: gleiche Klasse, ohne Rahmen, einfarbig. 16:10 mit einer Folie in 16:9, also Rand oben und unten.
        const int Left = 40, Top = 30, Width = 640, Height = 400;
        var ready = new TaskCompletionSource<nint>();
        var clicks = 0;
        WindowProcedure procedure = (w, m, a, b) =>
        {
            if (m == 0x0201) Interlocked.Increment(ref clicks);   // linke Maustaste
            return DefWindowProc(w, m, a, b);
        };
        new Thread(() =>
        {
            var kind = new WindowClass { Procedure = Marshal.GetFunctionPointerForDelegate(procedure), Name = "screenClass", Background = CreateSolidBrush(0x00FAF0E8) };
            RegisterClass(kind);
            var window = CreateWindowEx(0x88, "screenClass", "Show", 0x90000000, Left, Top, Width, Height, 0, 0, 0, 0);   // vorn, nicht in der Taskleiste
            ShowWindow(window, 5);
            UpdateWindow(window);
            ready.SetResult(window);
            while (GetMessage(out var m, 0, 0, 0) > 0) DispatchMessage(m);
        }) { IsBackground = true }.Start();
        var show = await ready.Task;
        var desktop = new WindowsDesktop();
        Equal("Laser: Fenster der Show gefunden", LaserWindow.Show, show);
        await Task.Delay(300);

        // Folie: 640 × 360, mittig. 25 % und 75 % davon
        int x = Left + 160, y = Top + 20 + 270;
        (int, int, int) At(int dx = 0, int dy = 0)
        {
            var screen = GetDC(0);
            var c = GetPixel(screen, x + dx, y + dy);
            ReleaseDC(0, screen);
            return (c & 255, c >> 8 & 255, c >> 16 & 255);
        }
        var plain = At();
        if (plain != (232, 240, 250) && RuntimeInformation.OSArchitecture == Architecture.Arm64)
        {
            Console.WriteLine("– Laser: hier nicht prüfbar, bei GitHub liegt auf Windows 11 die Ersteinrichtung über allem");
            return;
        }
        Equal("Laser: vorher ist nichts zu sehen", plain, (232, 240, 250));
        for (var i = 0; i < 6; i++)
        {
            desktop.Laser(0.25, 0.75, 16.0 / 9, "#1E6BFF", 2.5);
            await Task.Delay(50);
        }
        var (core, ring, beside) = (At(), At(dx: 7), At(dx: 40));
        Check("Laser: Punkt in der gewählten Farbe an der richtigen Stelle", ring is (< 60, > 90 and < 125, > 240) && core is (> 180, > 200, > 240) && beside == plain, $"Kern {core}, Ring {ring}, daneben {beside}");
        SetCursorPos(x, y);
        mouse_event(2, 0, 0, 0, 0);
        mouse_event(4, 0, 0, 0, 0);
        await Until(() => clicks > 0, 2);
        Equal("Laser: Klicks gehen an die Show durch", clicks, 1);
        SetCursorPos(0, 0);
        desktop.LaserOff();
        await Task.Delay(100);
        Equal("Laser: losgelassen, sofort weg", At(dx: 7), plain);
        desktop.Laser(0.25, 0.75, 16.0 / 9, "#FF0000", 2.5);
        await Task.Delay(600);
        Check("Laser: steht noch, wenn 0,6 s nichts kommt", At(dx: 7) is (> 240, < 30, < 30), At(dx: 7).ToString());
        await Task.Delay(700);
        Equal("Laser: nach 1 s von selbst weg", At(dx: 7), plain);
        desktop.ShowToFront();
        await Task.Delay(100);
        Equal("Show nach vorn geholt", GetForegroundWindow(), show);
        PostMessage(show, 0x0010, 0, 0);
        GC.KeepAlive(procedure);
    }

    static Task Account()
    {
        var desktop = new WindowsDesktop { Folder = Folder() };
        byte[] secret = [1, 2, 3, 4, 5, 6, 7, 8];
        var safe = desktop.Protect(secret);
        Check("Geheimnis verschlüsselt und wieder lesbar", desktop.Unprotect(safe).SequenceEqual(secret) && !Convert.ToHexString(safe).Contains("0102030405060708"));
        var before = desktop.StartsAtLogin;
        desktop.StartsAtLogin = true;
        var on = desktop.StartsAtLogin;
        desktop.StartsAtLogin = false;
        Check("Start beim Anmelden: an und aus", !before && on && !desktop.StartsAtLogin);
        Check("Name des Rechners", desktop.Name.Length > 0);
        return Task.CompletedTask;
    }

    /// Bei GitHub gibt es kein Bluetooth. Die Suche darf dann nichts melden und nicht abstürzen.
    static async Task NoRadio()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var found = 0;
        Exception? why = null;
        var radio = new Radio();
        try { await foreach (var _ in radio.Scan(end.Token)) found++; }
        catch (Exception e) { why = e; }
        Check("Bluetooth: ohne Funk bleibt die Suche still", found == 0 && why is OperationCanceledException, why?.Message ?? "");
        Check("Bluetooth: keins da heißt nicht „aus“", !radio.Off);
    }

    delegate nint WindowProcedure(nint window, uint message, nint a, nint b);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass { public uint Style; public nint Procedure; public int More, MoreWindow; public nint Module, Icon, Cursor, Background; public string? Menu; public string Name; }
    struct WindowMessage { public nint Window; public uint Kind; public nint A, B; public uint Time; public int X, Y; }

    [DllImport("ole32", CharSet = CharSet.Unicode)] static extern int CLSIDFromProgID(string name, out Guid id);
    [DllImport("oleaut32")] static extern int RegisterActiveObject([MarshalAs(UnmanagedType.IUnknown)] object app, in Guid id, uint flags, out int registration);
    [DllImport("oleaut32")] static extern int RevokeActiveObject(int registration, nint reserved);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(in WindowClass kind);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(uint more, string windowClass, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint DefWindowProc(nint window, uint message, nint a, nint b);
    [DllImport("user32")] static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] static extern bool UpdateWindow(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetMessage(out WindowMessage message, nint window, uint first, uint last);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint DispatchMessage(in WindowMessage message);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PostMessage(nint window, uint message, nint a, nint b);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] static extern void mouse_event(uint kind, int x, int y, uint data, nint more);
    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint context);
    [DllImport("gdi32")] static extern int GetPixel(nint context, int x, int y);
    [DllImport("gdi32")] static extern nint CreateSolidBrush(int color);
}
#endif
