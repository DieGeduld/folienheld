using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Folienheld;

/// Die App am Rechner: ein Symbol neben der Uhr, am Mac in der Menüleiste, und zwei Fenster. `quiet`: beim Anmelden gestartet, also ohne Fenster.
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

        tray.Icon = OperatingSystem.IsMacOS() ? Outline() : icon;
        MacOSProperties.SetIsTemplateIcon(tray, true);   // Der Mac färbt es passend zur Menüleiste ein.
        if (this.TryGetFeature<IActivatableLifetime>() is { } life) life.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) Open(); };   // am Mac noch einmal gestartet
        tray.Clicked += (_, _) => Open();
        tray.Menu = [Item("Folienheld öffnen", Open), Item("Klassen und Mitarbeit …", ShowClasses), new NativeMenuItemSeparator(), Item("Beenden", () => _ = Quit())];
        TrayIcon.SetIcons(this, [tray]);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        station.Start();
        Refresh();
        if (!quiet) Open();
        base.OnFrameworkInitializationCompleted();
    }

    /// Das Bild der App als Umriss: eine Folie mit dem Laserpunkt
    static WindowIcon Outline()
    {
        var picture = new RenderTargetBitmap(new(54, 54));
        using (var draw = picture.CreateDrawingContext())
        {
            draw.DrawRectangle(null, new Pen(Brushes.Black, 4), new Rect(3, 10, 48, 34), 7, 7);
            draw.DrawEllipse(Brushes.Black, null, new Point(37, 31), 6.5, 6.5);
        }
        return new(picture);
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
