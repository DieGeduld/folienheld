using Android.App;
using Android.Content.PM;
using Android.OS;
using Folienheld;
using Folienheld.Pruefung;

[assembly: UsesPermission(Android.Manifest.Permission.Internet)]
[assembly: UsesPermission(Android.Manifest.Permission.AccessNetworkState)]

[Activity(Name = "at.folienheld.kernpruefung.Start", Label = "Folienheld-Prüfung", MainLauncher = true, Exported = true, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize)]
public sealed class Start : Activity
{
    protected override void OnCreate(Bundle? saved)
    {
        base.OnCreate(saved);
        var only = Intent?.GetStringExtra("teile")?.Split(',') ?? [];
        void Print(string text) => Android.Util.Log.Info("Folienheld", text);
        Phone.Announce = port => Announcement.Begin(port, Print);
        _ = Task.Run(() => Checks.Run(Print, only));
    }
}
