using Android.App;
using Android.Content;
using Android.Net.Nsd;
using Android.Runtime;

namespace Folienheld;

/// Macht ein Android-Handy im WLAN auffindbar, solange es auf Rechner wartet. Gehört in `Phone.Announce`. Auf Apple-Geräten macht das der Kern selbst.
sealed class Announcement : Java.Lang.Object, NsdManager.IRegistrationListener
{
    readonly Action<string>? log;

    Announcement(Action<string>? log) => this.log = log;

    public static IDisposable Begin(int port, Action<string>? log = null)
    {
        var manager = (NsdManager)Application.Context.GetSystemService(Context.NsdService)!;
        var me = new Announcement(log);
        manager.RegisterService(new() { ServiceName = Guid.NewGuid().ToString("N")[..8], ServiceType = "_folienheld2._tcp", Port = port }, NsdProtocol.DnsSd, me);
        return new Ending(() =>
        {
            try { manager.UnregisterService(me); }
            catch (Java.Lang.IllegalArgumentException) { }   // die Anmeldung hatte nicht geklappt
        });
    }

    public void OnRegistrationFailed(NsdServiceInfo? service, [GeneratedEnum] NsdFailure error) => log?.Invoke($"Bonjour-Anmeldung: {error}");
    public void OnServiceRegistered(NsdServiceInfo? service) { }
    public void OnServiceUnregistered(NsdServiceInfo? service) { }
    public void OnUnregistrationFailed(NsdServiceInfo? service, [GeneratedEnum] NsdFailure error) { }

    /// Nicht `Announcement` selbst: Android meldet sich dort noch, wenn es längst freigegeben wäre.
    sealed class Ending(Action end) : IDisposable { public void Dispose() => end(); }
}
