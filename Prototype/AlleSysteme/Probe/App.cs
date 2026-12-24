using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent2;

namespace Probe;

public sealed class App : Application
{
    /// Fenster des Rechner-Programms; auf dem Handy bleibt es leer.
    public static Func<Window>? Desktop;

    public override void Initialize() => Styles.Add(new Fluent2Theme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = Desktop?.Invoke();
        else if (ApplicationLifetime is IActivityApplicationLifetime android) android.MainViewFactory = () => new PhoneView();
        else if (ApplicationLifetime is ISingleViewApplicationLifetime ios) ios.MainView = new PhoneView();
        base.OnFrameworkInitializationCompleted();
    }
}
