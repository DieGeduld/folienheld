using AppKit;
using Avalonia;
using Foundation;

namespace Folienheld;

static class Program
{
    static void Main()
    {
        NSApplication.Init();
        var desktop = new MacDesktop();
        using var log = new Diary(desktop.Folder);
        desktop.Log = log.Write;

        App app = null!;
        // Eine App ohne Fenster bremst macOS sonst aus, und das Handy verlöre die Verbindung. Schlafen darf der Mac trotzdem.
        var running = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.UserInitiated & ~NSActivityOptions.IdleSystemSleepDisabled, "Verbindung zum Handy");
        // Ob sie beim Anmelden von selbst startet, verrät macOS erst jetzt.
        using var started = NSApplication.Notifications.ObserveDidFinishLaunching((_, _) => { if (!AtLogin) app.Open(); });

        AppBuilder.Configure(() => app = new(new Station(desktop, log.Write), quiet: true))
            .UseAvaloniaNative().UseSkia().UseHarfBuzz().WithInterFont()
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .AfterSetup(_ => log.WatchWindows())
            .StartWithClassicDesktopLifetime([]);
        NSProcessInfo.ProcessInfo.EndActivity(running);
    }

    static bool AtLogin => NSAppleEventManager.SharedAppleEventManager.CurrentAppleEvent?.ParamDescriptorForKeyword(0x70726474)?.TypeCodeValue == 0x6C676974;   // keyAEPropData, keyAELaunchedAsLogInItem
}
