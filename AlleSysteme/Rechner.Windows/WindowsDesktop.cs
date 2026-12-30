using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using Avalonia.Controls;
using Microsoft.Win32;

namespace Folienheld;

/// Was Windows anders macht als andere Systeme
sealed class WindowsDesktop : IDesktop
{
    /// So startet Windows die App beim Anmelden: ohne Fenster.
    public const string Quiet = "--leise";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    readonly Lazy<LaserWindow> laser = new();
    readonly Radio radio = new();

    public string Name => Environment.MachineName;
    public string Folder { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Folienheld");

    public IPowerPoint PowerPoint { get; } = new PowerPoint(Running);

    /// Hängt sich nur an ein laufendes PowerPoint. Ein neues Objekt zu erzeugen, startete es ungefragt.
    internal static object? Running(bool idle) =>
        CLSIDFromProgID("PowerPoint.Application", out var id) == 0 && !(idle && Ending()) && GetActiveObject(id, 0, out var app) == 0 ? app : null;

    static bool Ending()
    {
        var running = Process.GetProcessesByName("POWERPNT");
        try { return running.All(p => p.MainWindowHandle == 0); }   // zählt nur sichtbare Fenster
        finally { foreach (var p in running) p.Dispose(); }
    }

    /// Windows erlaubt den Wechsel nur nach einer Eingabe, daher die Mausbewegung um 0. Die Referentenansicht („PodiumParent“) zuletzt, dort liest
    /// und tippt man. Mit ihr noch nicht am echten PowerPoint geprüft.
    public void ShowToFront()
    {
        for (var i = 0; i < 40 && LaserWindow.Show == 0; i++) Thread.Sleep(50);
        foreach (var window in new[] { LaserWindow.Show, FindWindow("PodiumParent", null) })
        {
            if (window == 0) continue;
            mouse_event(1, 0, 0, 0, 0);
            SetForegroundWindow(window);
        }
    }

    public void Laser(double x, double y, double aspect, string color, double size) => laser.Value.Point(x, y, aspect, color, size);
    public void LaserOff() { if (laser.IsValueCreated) laser.Value.Off(); }

    public bool InFront(Window window) => window.TryGetPlatformHandle()?.Handle == GetForegroundWindow();

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);

    public bool StartsAtLogin
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Folienheld") as string == Command;
        }
        set
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) key.SetValue("Folienheld", Command);
                else key.DeleteValue("Folienheld", throwOnMissingValue: false);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException) { }
        }
    }

    static string Command => $"\"{Environment.ProcessPath}\" {Quiet}";

    /// Eine andere Quelle nur bei der Prüfung in start.ps1
    public Updater Updates => field ??= new(Folder, Handover.Launch, Environment.GetEnvironmentVariable("FOLIENHELD_UPDATES"));

    public Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth => radio.Scan;
    public bool BluetoothOff => radio.Off;

    [DllImport("ole32", CharSet = CharSet.Unicode)] static extern int CLSIDFromProgID(string name, out Guid id);
    [DllImport("oleaut32")] static extern int GetActiveObject(in Guid id, nint reserved, [MarshalAs(UnmanagedType.IUnknown)] out object app);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindow(string windowClass, string? title);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern void mouse_event(uint kind, int x, int y, uint data, nint more);
}
