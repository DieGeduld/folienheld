using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Folienheld;

/// Die App am Rechner: ein Symbol neben der Uhr, am Mac in der Menüleiste. Ein Klick darauf klappt alles auf, nur der Sitzplan hat ein eigenes Fenster.
/// `quiet`: beim Anmelden gestartet, also zugeklappt.
public sealed class App(Station station, bool quiet = false) : Application
{
    readonly TrayIcon tray = new();
    MainWindow main = null!;
    ClassesWindow? classes;
    WindowIcon icon = null!;
    Action<string>? tip;
    int pending;

    public override void Initialize()
    {
        Look.Apply(this);
        Name = "Folienheld";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        icon = new(typeof(App).Assembly.GetManifestResourceStream("Folienheld.ico")!);
        main = new(station, icon, ShowClasses, () => _ = Quit());
        station.Changed += () => { if (Interlocked.Exchange(ref pending, 1) == 0) Dispatcher.UIThread.Post(Refresh); };

        if (this.TryGetFeature<IActivatableLifetime>() is { } life) life.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) Open(); };   // am Mac noch einmal gestartet
        tip = station.ShowIcon(main.Toggle, main.Leave);
        if (tip is null)
        {
            tip = text => tray.ToolTipText = text;
            tray.Icon = icon;
            tray.Clicked += (_, _) => main.Toggle();
            tray.Menu = [Item("Folienheld öffnen", Open), Item("Klassen und Mitarbeit …", ShowClasses), new NativeMenuItemSeparator(), Item("Beenden", () => _ = Quit())];
            TrayIcon.SetIcons(this, [tray]);
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        station.Start();
        Refresh();
        if (!quiet) Open();
        base.OnFrameworkInitializationCompleted();
    }

    static NativeMenuItem Item(string text, Action action)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }

    void Refresh()
    {
        pending = 0;
        main.Refresh();
        classes?.Refresh();
        tip!(station.Computer.Peer is { } peer ? $"Folienheld, verbunden mit {peer.Name}" : "Folienheld, kein Handy verbunden");
    }

    public void Open() => main.Open();

    void ShowClasses()
    {
        if (classes is null)
        {
            classes = new(station.Book, icon);
            if (station.InTray) classes.ShowInTaskbar = classes.CanMinimize = false;
            classes.Closed += (_, _) => classes = null;
        }
        classes.Show();
        classes.Activate();
    }

    async Task Quit()
    {
        main.Quitting = true;
        main.Hide();
        classes?.Close();
        tray.IsVisible = false;
        await station.Stop();
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
