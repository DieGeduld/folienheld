using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AppKit;
using CoreFoundation;
using Foundation;
using Security;
using ServiceManagement;

namespace Folienheld;

/// Was der Mac anders macht als andere Systeme
sealed class MacDesktop : IDesktop
{
    /// Eigene Ordner neben denen der jetzigen Mac-App. Die räumt in ihren alles weg, was sie nicht kennt.
    const string Own = "Folienheld-Test";
    static readonly string Library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");

    readonly MacPowerPoint powerPoint = new(new Office(), Path.Combine(Library, "Containers/com.microsoft.Powerpoint/Data/Library/Caches", Own), Path.Combine(Library, "Caches", Own));
    readonly ComputerRadio radio = new();
    readonly LaserPanel laser = new();

    public Action<string> Log { set => radio.Log = value; }

    public string Name { get; } = CFString.FromHandle(SCDynamicStoreCopyComputerName(0, 0), releaseHandle: true) ?? "Mac";
    public string Folder { get; } = Path.Combine(Library, "Application Support", Own);
    public IPowerPoint PowerPoint => powerPoint;
    public void ShowToFront() { }   // macht schon das Skript

    public void Laser(double x, double y, double aspect, string color, double size)
    {
        if (powerPoint.Stage is { } stage) NSApplication.SharedApplication.BeginInvokeOnMainThread(() => laser.Point(stage, x, y, aspect, color, size));
    }

    public void LaserOff() => NSApplication.SharedApplication.BeginInvokeOnMainThread(laser.Off);

    // Verschlüsselt mit einem Schlüssel, der im Schlüsselbund liegt: 12 Bytes Zufall, der Inhalt, 16 Bytes Prüfsumme
    public byte[] Protect(byte[] data)
    {
        var result = new byte[12 + data.Length + 16];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(Key(), 16);
        aes.Encrypt(result.AsSpan(0, 12), data, result.AsSpan(12, data.Length), result.AsSpan(12 + data.Length));
        return result;
    }

    public byte[] Unprotect(byte[] data)
    {
        var result = new byte[data.Length - 28];
        using var aes = new AesGcm(Key(), 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(12, result.Length), data.AsSpan(12 + result.Length), result);
        return result;
    }

    static byte[] Key()
    {
        using var entry = new SecRecord(SecKind.GenericPassword) { Service = Own, Account = "Kopplungen" };
        if (SecKeyChain.QueryAsData(entry, false, out var status) is { } known) return known.ToArray();
        var key = RandomNumberGenerator.GetBytes(32);
        entry.ValueData = NSData.FromArray(key);
        if (status == SecStatusCode.ItemNotFound) status = SecKeyChain.Add(entry);
        return status == SecStatusCode.Success ? key : throw new CryptographicException($"Schlüsselbund: {status}");
    }

    public bool StartsAtLogin
    {
        get => SMAppService.MainApp.Status == SMAppServiceStatus.Enabled;
        set { if (value) SMAppService.MainApp.Register(out _); else SMAppService.MainApp.Unregister(out _); }
    }

    public bool InTray => false;

    public (string Text, Action Allow)? Wish => Office.MayType ? null :
        ("Mit den Bedienungshilfen springt PowerPoint direkt zu einer Folie, statt sichtbar durch alle dazwischen zu blättern.", Office.AskToType);

    public Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth => radio.Scan;

    [DllImport("/System/Library/Frameworks/SystemConfiguration.framework/SystemConfiguration")] static extern nint SCDynamicStoreCopyComputerName(nint store, nint encoding);
}
