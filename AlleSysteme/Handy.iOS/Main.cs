using Avalonia;
using Avalonia.iOS;
using Avalonia.Media;
using Foundation;
using Security;
using UIKit;

namespace Folienheld;

[Register("AppDelegate")]
public sealed class AppDelegate : AvaloniaAppDelegate<IosApp>
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).With(new FontManagerOptions { DefaultFamilyName = SystemFont.Name });   // die Schrift des Systems, sonst wäre es Helvetica
}

public sealed class IosApp() : PhoneApp(new Handset())
{
    public override void OnFrameworkInitializationCompleted()
    {
        SystemFont.Use();
#if DEBUG
        Remote.Phone.Log = text => Console.WriteLine(text);
        // Der Simulator hat keine Kamera. Dort bringt handy.sh den Code beim Start mit.
        if (NSProcessInfo.ProcessInfo.Arguments.FirstOrDefault(a => a.StartsWith("code=")) is { } code) Remote.Phone.Scan(code[5..]);
#endif
        base.OnFrameworkInitializationCompleted();
        UIApplication.Notifications.ObserveDidEnterBackground(async (_, _) =>
        {
            var task = UIApplication.SharedApplication.BeginBackgroundTask(null);   // so lange friert iOS die App noch nicht ein
            await Remote.Sleep();
            UIApplication.SharedApplication.EndBackgroundTask(task);
        });
        UIApplication.Notifications.ObserveWillEnterForeground((_, _) => Remote.Wake());
    }
}

sealed class Handset : IHandset
{
    readonly UIImpactFeedbackGenerator haptic = new(UIImpactFeedbackStyle.Medium);
    PhoneRadio? radio;   // hält die Anmeldung am Leben

    public string Name { get; } = UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad ? "iPad" : "iPhone";
    public string Asks => $"Fragt dein {Name} jetzt nach dem lokalen Netzwerk und nach Bluetooth? Erlaube beides, sonst findet dich der Rechner nicht.";
    public string Missing => "Vielleicht fehlt die Erlaubnis für das lokale Netzwerk oder für Bluetooth.";
    public string Folder { get; } = Directory.CreateDirectory(Path(NSSearchPathDirectory.ApplicationSupportDirectory)).FullName;
    public string Cache { get; } = Path(NSSearchPathDirectory.CachesDirectory);

    static string Path(NSSearchPathDirectory folder) => NSSearchPath.GetDirectories(folder, NSSearchPathDomain.User)[0];

    /// Im Schlüsselbund und nur auf diesem Gerät, also auch nicht in der Datensicherung
    public byte[]? Pairings
    {
        get => SecKeyChain.QueryAsData(Entry(), false, out _)?.ToArray();
        set
        {
            using var data = NSData.FromArray(value!);
            var status = SecKeyChain.Update(Entry(), new SecRecord { ValueData = data });
            if (status == SecStatusCode.ItemNotFound)
            {
                var entry = Entry();
                (entry.ValueData, entry.Accessible) = (data, SecAccessible.AfterFirstUnlockThisDeviceOnly);
                status = SecKeyChain.Add(entry);
            }
            if (status != SecStatusCode.Success) Console.WriteLine($"Schlüsselbund: {status}");   // Dann muss man nach dem nächsten Start neu koppeln.
        }
    }

#if DEBUG
    /// Der Schlüsselbund überlebt das Löschen der App, also beginnt handy.sh damit.
    public Handset() { if (NSProcessInfo.ProcessInfo.Arguments.Contains("frisch")) SecKeyChain.Remove(Entry()); }
#endif

    static SecRecord Entry() => new(SecKind.GenericPassword) { Service = "Folienheld", Account = "Kopplungen" };

    public void StartRadio(Phone phone) => radio = new(phone);
    public bool BluetoothOff => radio?.Off == true;   // Vor dem ersten Koppeln unbekannt: Schon das Nachsehen löste die Frage nach der Erlaubnis aus.
    public Task<string?> ScanCode(Func<string, bool> accept) => Scanner.Scan(accept);
    public void OpenSettings() => UIApplication.SharedApplication.OpenUrl(new NSUrl(UIApplication.OpenSettingsUrlString), new NSDictionary(), null);
    public void Tap() => haptic.ImpactOccurred();
    public bool Awake { set => UIApplication.SharedApplication.IdleTimerDisabled = value; }
}
