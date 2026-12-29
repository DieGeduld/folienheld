using AppKit;
using Avalonia;
using Foundation;

namespace Folienheld;

static class Program
{
    static void Main(string[] args)
    {
        if (args is [Handover.Argument, var target, var before])
        {
            Handover.Run(target, int.Parse(before));
            return;
        }
        NSApplication.Init();
        var desktop = new MacDesktop();
        using var log = new Diary(desktop.Folder);
        desktop.Log = log.Write;
        _ = Task.Run(desktop.Updates.Clean);

        App app = null!;
        // Eine App ohne Fenster bremst macOS sonst aus, und das Handy verlöre die Verbindung. Schlafen darf der Mac trotzdem.
        var running = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.UserInitiated & ~NSActivityOptions.IdleSystemSleepDisabled, "Verbindung zum Handy");
        // Ob sie beim Anmelden von selbst startet, verrät macOS erst jetzt, und wo das Symbol steht, noch 0,2 s später.
        using var started = NSApplication.Notifications.ObserveDidFinishLaunching((_, _) => { if (!AtLogin) NSTimer.CreateScheduledTimer(0.5, _ => app.Open()); });
        // Ist kein Fenster mehr offen, bekommt das vorige Programm die Tastatur zurück. Sonst reagierte PowerPoint erst nach einem Klick wieder auf Tasten.
        using var closed = NSWindow.Notifications.ObserveDidResignKey((_, _) => NSApplication.SharedApplication.BeginInvokeOnMainThread(() =>
        {
            var me = NSApplication.SharedApplication;
            if (!me.Active || me.KeyWindow is not null) return;
            me.Hide(me);
            me.UnhideWithoutActivation();
        }));

        AppBuilder.Configure(() => app = new(new Station(desktop, log.Write), quiet: true))
            .UseAvaloniaNative().UseSkia().UseHarfBuzz().WithInterFont()
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .AfterSetup(_ =>
            {
                log.WatchWindows();
                if (args is [Handover.Failed, var why]) desktop.Updates.Failed(why);
            })
            .StartWithClassicDesktopLifetime([]);
        NSProcessInfo.ProcessInfo.EndActivity(running);
    }

    static bool AtLogin => NSAppleEventManager.SharedAppleEventManager.CurrentAppleEvent?.ParamDescriptorForKeyword(0x70726474)?.TypeCodeValue == 0x6C676974;   // keyAEPropData, keyAELaunchedAsLogInItem
}
