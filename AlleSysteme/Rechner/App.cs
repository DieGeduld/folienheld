using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Folienheld;

/// Die App am Rechner: ein Symbol neben der Uhr und zwei Fenster. `quiet`: beim Anmelden gestartet, also ohne Fenster.
public sealed class App(Station station, bool quiet = false) : Application
{
    readonly TrayIcon tray = new();
    MainWindow main = null!;
    ClassesWindow? classes;
    WindowIcon icon = null!;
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

        tray.Icon = icon;
        tray.Clicked += (_, _) => Open();
        tray.Menu = [Item("Folienheld öffnen", Open), Item("Klassen und Mitarbeit …", ShowClasses), new NativeMenuItemSeparator(), Item("Beenden", () => _ = Quit())];
        TrayIcon.SetIcons(this, [tray]);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life) life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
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
        tray.ToolTipText = station.Computer.Peer is { } peer ? $"Folienheld, verbunden mit {peer.Name}" : "Folienheld, kein Handy verbunden";
    }

    /// Zeigt das Fenster, auch wenn die App ein zweites Mal gestartet wird.
    public void Open()
    {
        main.Welcome();
        main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
    }

    void ShowClasses()
    {
        if (classes is null)
        {
            classes = new(station.Book, icon);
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
