using Android.App;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Security.Keystore;
using Android.Views;
using Avalonia.Android;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Aes = Javax.Crypto.Cipher;
using Permission = Android.Content.PM.Permission;

namespace Folienheld;

[Application]
public sealed class Program(nint handle, JniHandleOwnership owner) : AvaloniaAndroidApplication<AndroidApp>(handle, owner)
{
    public override void OnCreate()
    {
        Phone.Announce = port => Announcement.Begin(port, Log);
        base.OnCreate();
    }

    public static void Log(string text) => Android.Util.Log.Info("Folienheld", text);
}

public sealed class AndroidApp : PhoneApp
{
    internal static readonly Handset Handset = new();

    public AndroidApp() : base(Handset)
    {
#if DEBUG
        Remote.Phone.Log = Program.Log;
#endif
    }
}

/// Das eine Fenster der App. Sie lebt länger als dieses: Android wirft es weg und baut es neu, wann es will.
[Activity(Name = "at.folienheld.Start", Label = "Folienheld", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Density | ConfigChanges.UiMode | ConfigChanges.FontScale | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
public sealed class Start : AvaloniaMainActivity
{
    static Remote Remote => ((AndroidApp)Avalonia.Application.Current!).Remote;

    readonly Dictionary<int, TaskCompletionSource> asked = [];

    /// Die App ist nicht mehr zu sehen.
    internal event Action? Left;

    protected override void OnStart()
    {
        base.OnStart();
        AndroidApp.Handset.Window = this;
        Remote.Wake();
    }

    /// Nicht schon in `OnPause`: Das kommt auch, wenn nur eine Frage des Systems darüberliegt.
    protected override void OnStop()
    {
        _ = Remote.Sleep();
        Left?.Invoke();
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        if (AndroidApp.Handset.Window == this) AndroidApp.Handset.Window = null;
        base.OnDestroy();
    }

    internal bool Allowed(params string[] what) => what.All(w => CheckSelfPermission(w) == Permission.Granted);

    /// Fragt nach dem, was noch nicht erlaubt ist. Nach zweimal Nein fragt Android nicht mehr, dann kommt die Antwort sofort.
    internal async Task<bool> Ask(params string[] what)
    {
        if (Allowed(what)) return true;
        var answer = new TaskCompletionSource();
        asked[asked.Count + 1] = answer;
        RequestPermissions(what, asked.Count);
        await answer.Task;
        return Allowed(what);
    }

    public override void OnRequestPermissionsResult(int request, string[] permissions, Permission[] results)
    {
        base.OnRequestPermissionsResult(request, permissions, results);
        asked.GetValueOrDefault(request)?.TrySetResult();
    }
}

sealed class Handset : IHandset
{
    static readonly Context app = Android.App.Application.Context;
    /// Von hier kommt nichts in Googles Datensicherung und nichts beim Umzug auf ein neues Handy mit.
    static readonly string safe = app.NoBackupFilesDir!.AbsolutePath, vault = Path.Combine(safe, "kopplungen");

    Start? window;
    Radio? radio;
    bool asked;

    /// null: Gerade gibt es keins.
    public Start? Window
    {
        get => window;
        set { window = value; _ = OpenRadio(); }
    }

    public string Name { get; } = app.Resources!.Configuration!.SmallestScreenWidthDp >= 600 ? "Tablet" : "Handy";
    public string Folder => safe;
    public string Cache { get; } = app.CacheDir!.AbsolutePath;
    public string Asks => $"Fragt dein {Name} jetzt nach Geräten in der Nähe? Erlaube es, dann geht es auch ohne WLAN.";
    public string Missing => "Vielleicht fehlt die Erlaubnis für Geräte in der Nähe.";

    /// Verschlüsselt mit einem Schlüssel, der das Gerät nicht verlässt
    public byte[]? Pairings
    {
        get
        {
            if (!File.Exists(vault)) return null;
            try
            {
                var all = File.ReadAllBytes(vault);
                var aes = Aes.GetInstance("AES/GCM/NoPadding")!;
                aes.Init(CipherMode.DecryptMode, Key(), new GCMParameterSpec(128, all, 0, 12));
                return aes.DoFinal(all, 12, all.Length - 12);
            }
            catch (Exception e) { Program.Log($"Kopplungen nicht lesbar: {e.Message}"); return null; }   // Dann muss man neu koppeln. Manche Geräte verlieren den Schlüssel bei einem Update.
        }
        set
        {
            try
            {
                var aes = Aes.GetInstance("AES/GCM/NoPadding")!;
                aes.Init(CipherMode.EncryptMode, Key());
                File.WriteAllBytes(vault + ".neu", [.. aes.GetIV()!, .. aes.DoFinal(value)!]);
                File.Move(vault + ".neu", vault, overwrite: true);
            }
            catch (Exception e) { Program.Log($"Kopplungen nicht gespeichert: {e.Message}"); }   // Dann muss man nach dem nächsten Start neu koppeln.
        }
    }

    static Java.Security.IKey Key()
    {
        const string store = "AndroidKeyStore", name = "Kopplungen";
        var keys = Java.Security.KeyStore.GetInstance(store)!;
        keys.Load(null);
        if (keys.GetKey(name, null) is { } key) return key;
        var maker = KeyGenerator.GetInstance("AES", store)!;
        maker.Init(new KeyGenParameterSpec.Builder(name, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt).SetBlockModes("GCM").SetEncryptionPaddings("NoPadding").SetKeySize(256).Build());
        return maker.GenerateKey()!;
    }

    public void StartRadio(Phone phone)
    {
        radio = new(phone);
        _ = OpenRadio();
    }

    /// Fragt je Start der App einmal nach der Erlaubnis. Ohne sie geht alles nur im WLAN.
    async Task OpenRadio()
    {
        if (radio is null || Window is not { } there) return;
        string[] needed = OperatingSystem.IsAndroidVersionAtLeast(31) ? [Android.Manifest.Permission.BluetoothAdvertise, Android.Manifest.Permission.BluetoothConnect] : [];
        if (!there.Allowed(needed))
        {
            if (asked) return;
            asked = true;
            if (!await there.Ask(needed)) return;
        }
        radio.Open();
    }

    public bool BluetoothOff => (app.GetSystemService(Context.BluetoothService) as BluetoothManager)?.Adapter is { IsEnabled: false };

    public Task<string?> ScanCode(Func<string, bool> accept) => Window is { } there ? Scanner.Scan(there, accept) : Task.FromResult<string?>(null);

    public void OpenSettings()
    {
        var there = new Intent(Android.Provider.Settings.ActionApplicationDetailsSettings, Android.Net.Uri.FromParts("package", app.PackageName, null));
        Window?.StartActivity(there);
    }

    public void Tap() => Window?.Window?.DecorView.PerformHapticFeedback(FeedbackConstants.VirtualKey);

    public bool Awake
    {
        set
        {
            if (Window?.Window is not { } screen || screen.Attributes!.Flags.HasFlag(WindowManagerFlags.KeepScreenOn) == value) return;
            if (value) screen.AddFlags(WindowManagerFlags.KeepScreenOn); else screen.ClearFlags(WindowManagerFlags.KeepScreenOn);
        }
    }
}
