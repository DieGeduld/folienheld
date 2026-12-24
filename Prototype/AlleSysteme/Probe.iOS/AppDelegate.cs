using Avalonia;
using Avalonia.iOS;
using Foundation;
using UIKit;

namespace Probe.iOS;

[Register("AppDelegate")]
public sealed class AppDelegate : AvaloniaAppDelegate<App>
{
    static Bluetooth? bluetooth;   // hält die Anmeldung am Leben

    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        PhoneView.Device = UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad ? "iPad" : "iPhone";   // Gerätename enthielte den Vornamen
        var haptic = new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Medium);
        PhoneView.Haptic = haptic.ImpactOccurred;
        PhoneView.Radio = link => bluetooth = new Bluetooth(link);
        return base.CustomizeAppBuilder(builder).AfterSetup(_ => UIApplication.SharedApplication.IdleTimerDisabled = true);
    }
}
