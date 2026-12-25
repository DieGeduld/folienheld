using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Threading;

namespace Folienheld;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Folienheld", out var first);
        if (!first)   // Die App läuft schon, vielleicht nur neben der Uhr: Dann zeigt sie ihr Fenster.
        {
            AllowSetForegroundWindow(-1);
            open.Set();
            return;
        }
        var desktop = new WindowsDesktop();
        Directory.CreateDirectory(desktop.Folder);
        using var log = new Diary(Path.Combine(desktop.Folder, "protokoll.txt"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write($"Abgestürzt: {e.ExceptionObject}");
        log.Write($"Folienheld {typeof(Program).Assembly.GetName().Version?.ToString(3)}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}");

        App app = null!;
        AppBuilder.Configure(() => app = new(new Station(desktop, log.Write), quiet: args.Contains(WindowsDesktop.Quiet)))
            .UseWin32().UseSkia().UseHarfBuzz().WithInterFont()
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })   // zwei schlichte Fenster brauchen keine Grafikkarte, deren Treiber abstürzen kann
            .AfterSetup(_ =>
            {
                ThreadPool.RegisterWaitForSingleObject(open, (_, _) => Dispatcher.UIThread.Post(app.Open), null, Timeout.Infinite, executeOnlyOnce: false);
                Dispatcher.UIThread.UnhandledException += (_, e) =>   // Ein Fehler in einem Fenster soll nicht mitten im Unterricht die Fernbedienung kosten.
                {
                    log.Write($"Fehler im Fenster: {e.Exception}");
                    e.Handled = true;
                };
            })
            .StartWithClassicDesktopLifetime([]);
    }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
}

/// Was seit dem letzten Start passiert ist. Bleibt auf dem Rechner und hilft, wenn etwas nicht klappt.
sealed class Diary(string file) : IDisposable
{
    const int Most = 2_000_000;   // Zeichen, danach schweigt es
    readonly Lock gate = new();
    readonly StreamWriter? writer = Open(file);
    int written;

    static StreamWriter? Open(string file)
    {
        try { return new(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }   // ohne Protokoll läuft alles andere trotzdem
    }

    public void Write(string text)
    {
        lock (gate)
        {
            if (written > Most) return;
            var line = $"{DateTime.Now:HH:mm:ss.fff} {text}";
            written += line.Length;
            try { writer?.WriteLine(line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        }
    }

    public void Dispose() { lock (gate) writer?.Dispose(); }
}
