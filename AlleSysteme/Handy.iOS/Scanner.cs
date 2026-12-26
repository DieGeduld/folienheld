using AVFoundation;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using UIKit;

namespace Folienheld;

/// Zeigt das Bild der Kamera und liest QR-Codes, bis `accept` einen annimmt oder man abbricht.
sealed class Scanner : UIViewController, IAVCaptureMetadataOutputObjectsDelegate, IUIAdaptivePresentationControllerDelegate
{
    readonly Func<string, bool> accept;
    readonly AVCaptureSession session = new();
    readonly AVCaptureVideoPreviewLayer picture;
    readonly AVCaptureDeviceRotationCoordinator level;
    IDisposable? turning;
    readonly DispatchQueue queue = new("folienheld.kamera");   // Starten und Stoppen dauern, das soll die Oberfläche nicht aufhalten.
    readonly TaskCompletionSource<string?> done = new();
    readonly UILabel hint = new()
    {
        Text = "Halte die Kamera auf den QR-Code, den Folienheld am Rechner zeigt.", TextColor = UIColor.White, Lines = 0, TextAlignment = UITextAlignment.Center,
        Font = UIFont.PreferredHeadline!, TranslatesAutoresizingMaskIntoConstraints = false
    };

    /// Liefert, was für den Benutzer nicht geklappt hat.
    public static async Task<string?> Scan(Func<string, bool> accept)
    {
        if (!await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video)) return "Folienheld darf die Kamera nicht verwenden. Erlaube es in den Einstellungen, sonst lässt sich der QR-Code nicht lesen.";
        if (AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Video) is not { } camera || AVCaptureDeviceInput.FromDevice(camera) is not { } input) return "Dieses Gerät hat keine Kamera.";
        var page = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().First().KeyWindow!.RootViewController!;
        var scanner = new Scanner(accept, camera, input);
        page.PresentViewController(scanner, true, null);
        scanner.PresentationController!.Delegate = scanner;
        return await scanner.done.Task;
    }

    Scanner(Func<string, bool> accept, AVCaptureDevice camera, AVCaptureDeviceInput input)
    {
        this.accept = accept;
        session.AddInput(input);
        var codes = new AVCaptureMetadataOutput();
        session.AddOutput(codes);
        codes.SetDelegate(this, DispatchQueue.MainQueue);
        codes.MetadataObjectTypes = AVMetadataObjectType.QRCode;
#pragma warning disable CA1416   // gibt es nicht am Mac, dort läuft das hier aber auch nie
        if (session.MultitaskingCameraAccessSupported) session.MultitaskingCameraAccessEnabled = true;   // iPad mit mehreren Fenstern
#pragma warning restore CA1416
        picture = new(session) { VideoGravity = AVLayerVideoGravity.ResizeAspectFill };
        level = new(camera, picture);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.Black;
        View.Layer.AddSublayer(picture);
        var cancel = UIButton.FromType(UIButtonType.System);
        var look = UIButtonConfiguration.GrayButtonConfiguration;
        (look.Title, look.BaseForegroundColor, look.CornerStyle, look.ButtonSize) = ("Abbrechen", UIColor.White, UIButtonConfigurationCornerStyle.Capsule, UIButtonConfigurationSize.Large);
        cancel.Configuration = look;
        cancel.TranslatesAutoresizingMaskIntoConstraints = false;
        cancel.TouchUpInside += (_, _) => End();
        var shade = new UIView { BackgroundColor = UIColor.Black.ColorWithAlpha(0.55f), TranslatesAutoresizingMaskIntoConstraints = false };
        View.AddSubviews(shade, hint, cancel);
        var safe = View.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints([
            shade.TopAnchor.ConstraintEqualTo(View.TopAnchor), shade.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor), shade.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            shade.BottomAnchor.ConstraintEqualTo(hint.BottomAnchor, 20),
            hint.TopAnchor.ConstraintEqualTo(safe.TopAnchor, 24), hint.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor, 24), hint.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor, -24),
            cancel.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor), cancel.BottomAnchor.ConstraintEqualTo(safe.BottomAnchor, -24)
        ]);
        // Bis das Bild im Fenster hängt, meldet iOS 0 Grad, dann stünde es quer. Darum fragen wir auch bei jeder neuen Anordnung nach.
        turning = level.AddObserver("videoRotationAngleForHorizonLevelPreview", NSKeyValueObservingOptions.New, _ => Turn());
        queue.DispatchAsync(session.StartRunning);
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        picture.Frame = View!.Bounds;
        Turn();
    }

    void Turn()
    {
        var angle = level.VideoRotationAngleForHorizonLevelPreview;
        if (picture.Connection is { } connection && connection.IsVideoRotationAngleSupported(angle)) connection.VideoRotationAngle = angle;
    }

    [Export("captureOutput:didOutputMetadataObjects:fromConnection:")]
    public void DidOutputMetadataObjects(AVCaptureMetadataOutput output, AVMetadataObject[] found, AVCaptureConnection connection)
    {
        if (done.Task.IsCompleted || found.Length == 0) return;
        if (found.OfType<AVMetadataMachineReadableCodeObject>().Any(c => c.StringValue is { } text && accept(text))) End();
        else hint.Text = "Das ist kein QR-Code von Folienheld.";
    }

    /// Heruntergewischt
    [Export("presentationControllerDidDismiss:")]
    public void DidDismiss(UIPresentationController controller) => End();

    void End()
    {
        if (!done.TrySetResult(null)) return;
        turning?.Dispose();
        queue.DispatchAsync(session.StopRunning);
        DismissViewController(true, null);
    }
}
