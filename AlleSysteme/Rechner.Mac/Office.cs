using System.Runtime.InteropServices;
using AppKit;
using CoreGraphics;
using Foundation;
using ImageIO;
using ObjCRuntime;

namespace Folienheld;

/// Der Weg zu PowerPoint: das Skript, getippte Foliennummern und die Seiten aus dem PDF
sealed class Office : IMacOffice
{
    /// Schneller nimmt PowerPoint die Tasten nicht an.
    const int KeyPause = 150;
    static readonly ushort[] Digits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25];
    const ushort Return = 36;

    NSAppleScript? script;   // bleibt geladen, denn es merkt sich die gewählte Präsentation. `MacPowerPoint` benutzt es immer vom selben Thread.
    NSObject? awake;

    static NSRunningApplication? Running => NSRunningApplication.GetRunningApplications("com.microsoft.Powerpoint").FirstOrDefault();

    public string? Script(params string[] command)
    {
        using var pool = new NSAutoreleasePool();
        if (Running is null) return null;
        NSDictionary? error;
        if (script is null)
        {
            var loaded = new NSAppleScript(NSBundle.MainBundle.GetUrlForResource("powerpoint", "scpt")!, out error);
            if (error is not null) throw Failure(error);
            script = loaded;
        }
        var words = NSAppleEventDescriptor.ListDescriptor;
        foreach (var word in command) words.InsertDescriptor(NSAppleEventDescriptor.DescriptorWithString(word), 0);   // 0: hinten anfügen
        var parameters = NSAppleEventDescriptor.ListDescriptor;
        parameters.InsertDescriptor(words, 0);
        // „ascr“, „psbr“: ruft einen Handler im Skript auf, hier `perform`
        var call = Runtime.GetNSObject<NSAppleEventDescriptor>(AppleEvent(Class.GetHandle(typeof(NSAppleEventDescriptor)), Selector.GetHandle("appleEventWithEventClass:eventID:targetDescriptor:returnID:transactionID:"), 0x61736372, 0x70736272, NSAppleEventDescriptor.CurrentProcessDescriptor.Handle, -1, 0))!;
        call.SetParamDescriptor(NSAppleEventDescriptor.DescriptorWithString("perform"), 0x736E616D);   // „snam“
        call.SetParamDescriptor(parameters, 0x2D2D2D2D);   // „----“
        var answer = script.ExecuteAppleEvent(call, out error);
        return error is null ? answer.StringValue ?? "" : throw Failure(error);
    }

    static ScriptException Failure(NSDictionary error) =>
        new((error["NSAppleScriptErrorNumber"] as NSNumber)?.Int32Value ?? 0, $"{error["NSAppleScriptErrorMessage"] ?? error}");

    public static bool MayType => AXIsProcessTrustedWithOptions(0);
    public static void AskToType() => AXIsProcessTrustedWithOptions(NSDictionary.FromObjectAndKey(NSNumber.FromBoolean(true), new NSString("AXTrustedCheckOptionPrompt")).Handle);

    public bool Type(int position)
    {
        if (!MayType || Running is not { } app) return false;
        app.Activate(NSApplicationActivationOptions.Default);
        Thread.Sleep(KeyPause);
        foreach (var key in $"{position}".Select(d => Digits[d - '0']).Append(Return))
        {
            foreach (var down in new[] { true, false })
            {
                using var press = new CGEvent(null, key, down);
                press.PostToPid(app.ProcessIdentifier);
            }
            Thread.Sleep(KeyPause);
        }
        return true;
    }

    public byte[] Page(string pdf, int number, int width, int height)
    {
        using var pool = new NSAutoreleasePool();
        using var file = CGPDFDocument.FromFile(pdf);
        using var page = file?.GetPage(number) ?? throw new IOException($"Seite {number} fehlt.");
        var box = page.GetBoxRect(CGPDFBox.Media);
        using var colors = CGColorSpace.CreateSrgb();
        using var canvas = new CGBitmapContext(0, width, height, 8, 0, colors, CGImageAlphaInfo.NoneSkipLast);
        canvas.SetFillColor(1, 1, 1, 1);
        canvas.FillRect(new(0, 0, width, height));
        canvas.InterpolationQuality = CGInterpolationQuality.High;
        var scale = NFloat.Min(width / box.Width, height / box.Height);
        canvas.TranslateCTM((width - box.Width * scale) / 2, (height - box.Height * scale) / 2);
        canvas.ScaleCTM(scale, scale);
        canvas.TranslateCTM(-box.X, -box.Y);
        canvas.DrawPDFPage(page);
        using var picture = canvas.ToImage()!;
        using var jpeg = new NSMutableData();
        using var writer = CGImageDestination.Create(jpeg, "public.jpeg", 1)!;
        writer.AddImage(picture, new CGImageDestinationOptions { LossyCompressionQuality = 0.75f });
        writer.Close();
        return jpeg.ToArray();
    }

    public bool Awake
    {
        set
        {
            if (value == awake is not null) return;
            if (value) awake = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.IdleDisplaySleepDisabled | NSActivityOptions.IdleSystemSleepDisabled, "Präsentation läuft");
            else
            {
                NSProcessInfo.ProcessInfo.EndActivity(awake!);
                awake = null;
            }
        }
    }

    // fehlt in .NET
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] static extern nint AppleEvent(nint type, nint selector, uint eventClass, uint eventId, nint target, short returnId, int transaction);
    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")] [return: MarshalAs(UnmanagedType.I1)] static extern bool AXIsProcessTrustedWithOptions(nint options);
}
