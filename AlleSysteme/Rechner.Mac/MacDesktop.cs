using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AppKit;
using Avalonia.Controls;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Security;
using ServiceManagement;

namespace Folienheld;

/// Was der Mac anders macht als andere Systeme
sealed class MacDesktop : IDesktop
{
    /// So heißen die eigenen Ordner, wie schon bei der ersten Mac-App. Deren `klassen.json` hat denselben Aufbau, die Klassen sind also gleich da.
    const string Own = "Folienheld";
    /// Bis 0.4.0 hieß die App am Mac so.
    const string Before = "Folienheld-Test";
    static readonly string Library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");

    readonly MacPowerPoint powerPoint = new(new Office(), Path.Combine(Library, "Containers/com.microsoft.Powerpoint/Data/Library/Caches", Own), Path.Combine(Library, "Caches", Own));
    readonly ComputerRadio radio = new();
    readonly LaserPanel laser = new();

    public Action<string> Log { set => radio.Log = value; }

    public string Name { get; } = CFString.FromHandle(SCDynamicStoreCopyComputerName(0, 0), releaseHandle: true) ?? "Mac";
    public string Folder { get; } = Moved(Path.Combine(Library, "Application Support"));
    public IPowerPoint PowerPoint => powerPoint;
    public void ShowToFront() { }   // macht schon das Skript

    public void Laser(double x, double y, double aspect, string color, double size)
    {
        if (powerPoint.Stage is { } stage) NSApplication.SharedApplication.BeginInvokeOnMainThread(() => laser.Point(stage, x, y, aspect, color, size));
    }

    public void LaserOff() => NSApplication.SharedApplication.BeginInvokeOnMainThread(laser.Off);

    /// Holt Kopplungen, Einstellungen und Klassen aus dem Ordner, der bis 0.4.0 galt. Was es im neuen schon gibt, bleibt im alten liegen.
    static string Moved(string support)
    {
        var (from, to) = (Path.Combine(support, Before), Path.Combine(support, Own));
        try
        {
            if (!Directory.Exists(from)) return to;
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from)) if (!File.Exists(Path.Combine(to, Path.GetFileName(file)))) File.Move(file, Path.Combine(to, Path.GetFileName(file)));
            if (Directory.Exists(Updater.WorkIn(from))) Directory.Delete(Updater.WorkIn(from), true);
            Directory.Delete(from);   // gelingt nur, wenn er leer ist
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return to;
    }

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
        using var entry = new SecRecord(SecKind.GenericPassword) { Service = Before, Account = "Kopplungen" };   // unter neuem Namen wären alle Kopplungen weg
        if (SecKeyChain.QueryAsData(entry, false, out var status) is { } known) return known.ToArray();
        var key = RandomNumberGenerator.GetBytes(32);
        entry.ValueData = NSData.FromArray(key);
        if (status == SecStatusCode.ItemNotFound) status = SecKeyChain.Add(entry);
        return status == SecStatusCode.Success ? key : throw new CryptographicException($"Schlüsselbund: {status}");
    }

    static readonly string? Rehearsal = Environment.GetEnvironmentVariable("FOLIENHELD_UPDATES");   // nur für mac-update.sh

    public bool StartsAtLogin
    {
        // Schon das Nachsehen trägt den Ort dieser App als Anmeldeobjekt ein. Nach der Probe würde sonst beim Anmelden deren Kopie starten.
        get => Rehearsal is null && SMAppService.MainApp.Status == SMAppServiceStatus.Enabled;
        set { if (value) SMAppService.MainApp.Register(out _); else SMAppService.MainApp.Unregister(out _); }
    }

    public bool InTray => false;

    NSStatusItem? icon;
    NSObject? clicks;

    public Action<string>? ShowIcon(Action click, Action away)
    {
        icon = NSStatusBar.SystemStatusBar.CreateStatusItem(NSStatusItemLength.Square);
        var button = icon.Button!;
        button.Image = Outline();
        button.Activated += (_, _) => click();
        // Klicks in andere Programme. Ein anderes Symbol in der Menüleiste nimmt diesem Fenster nicht einmal die Tastatur weg.
        clicks = NSEvent.AddGlobalMonitorForEventsMatchingMask(NSEventMask.LeftMouseDown | NSEventMask.RightMouseDown, _ => away());
        return text => button.ToolTip = text;
    }

    /// Das Bild der App als Umriss: eine Folie mit dem Laserpunkt. Der Mac färbt es passend zur Menüleiste ein.
    static NSImage Outline()
    {
        var picture = NSImage.ImageWithSize(new(17, 17), flipped: true, _ =>
        {
            var slide = NSBezierPath.FromRoundedRect(new(1, 3.1, 15, 10.7), 2.2f, 2.2f);
            slide.LineWidth = 1.25f;
            slide.Stroke();
            NSBezierPath.FromOvalInRect(new(9.6, 7.7, 4.1, 4.1)).Fill();
            return true;
        });
        picture.Template = true;
        picture.AccessibilityDescription = "Folienheld";   // für VoiceOver
        return picture;
    }

    /// Linksbündig unter das Symbol, wie ein Menü. Ist die Menüleiste im Vollbild eingefahren, liegt es über dem Rand. Gleich nach dem Start hat es
    /// noch keinen Platz, dann oben rechts. macOS zählt von unten nach oben.
    public void Place(Window window)
    {
        if (window.TryGetPlatformHandle() is not { } handle || ObjCRuntime.Runtime.GetNSObject<NSWindow>(handle.Handle) is not { } panel) return;
        // Auch über einer Show im Vollbild. Sonst spränge der Mac von ihr weg auf den Schreibtisch.
        panel.CollectionBehavior = NSWindowCollectionBehavior.MoveToActiveSpace | NSWindowCollectionBehavior.FullScreenAuxiliary;
        var at = icon?.Button?.Window?.Frame ?? CGRect.Empty;
        var under = NSScreen.Screens.Where(s => at.GetMidX() > s.Frame.GetMinX() && at.GetMidX() < s.Frame.GetMaxX() && at.GetMidY() > s.Frame.GetMidY())
            .MinBy(s => Math.Abs(s.Frame.GetMaxY() - at.GetMidY()));
        var free = (under ?? NSScreen.Screens[0]).VisibleFrame;
        window.MaxHeight = free.Height - 16;
        var right = free.GetMaxX() - panel.Frame.Width - 8;
        panel.SetFrameTopLeftPoint(new(under is null ? right : Math.Clamp(at.GetMinX(), free.GetMinX() + 8, right), Math.Min(under is null ? free.GetMaxY() : at.GetMinY(), free.GetMaxY()) - 5));
    }

    public (string Text, Action Allow)? Wish => Office.MayType ? null :
        ("Mit den Bedienungshilfen springt PowerPoint direkt zu einer Folie, statt sichtbar durch alle dazwischen zu blättern.", Office.AskToType);

    public Updater Updates => field ??= new(Folder, Handover.Launch, Rehearsal, NSBundle.MainBundle.BundlePath);

    public Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth => radio.Scan;
    public bool BluetoothOff => radio.Off;

    [DllImport("/System/Library/Frameworks/SystemConfiguration.framework/SystemConfiguration")] static extern nint SCDynamicStoreCopyComputerName(nint store, nint encoding);
}
