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
        using var log = new Diary(desktop.Folder);
        App app = null!;
        AppBuilder.Configure(() => app = new(new Station(desktop, log.Write), quiet: args.Contains(WindowsDesktop.Quiet)))
            .UseWin32().UseSkia().UseHarfBuzz().WithInterFont()
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })   // zwei schlichte Fenster brauchen keine Grafikkarte, deren Treiber abstürzen kann
            .AfterSetup(_ =>
            {
                ThreadPool.RegisterWaitForSingleObject(open, (_, _) => Dispatcher.UIThread.Post(app.Open), null, Timeout.Infinite, executeOnlyOnce: false);
                log.WatchWindows();
            })
            .StartWithClassicDesktopLifetime([]);
    }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
}
