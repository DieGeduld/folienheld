using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Folienheld;

/// Zeigt das Bild der Kamera und liest QR-Codes, bis `accept` einen annimmt oder man abbricht. Ein Dialog, kein eigenes Fenster der App:
/// Das alte gälte sonst als verlassen, und damit bräche auch das Koppeln ab.
sealed class Scanner : Java.Lang.Object, ISurfaceHolderCallback
{
    readonly Start window;
    readonly Func<string, bool> accept;
    readonly CameraManager cameras;
    readonly string id;
    readonly Android.Util.Size size;
    readonly int sensor;
    readonly Dialog dialog;
    readonly FrameLayout page;
    readonly SurfaceView picture;
    readonly TextView hint;
    readonly ImageReader reader;
    readonly HandlerThread thread = new("folienheld.kamera");
    readonly Handler queue;
    readonly TaskCompletionSource<string?> done = new();
    CameraDevice? camera;
    bool opening;

    /// Liefert, was für den Benutzer nicht geklappt hat.
    public static async Task<string?> Scan(Start window, Func<string, bool> accept)
    {
        if (!await window.Ask(Android.Manifest.Permission.Camera)) return "Folienheld darf die Kamera nicht verwenden. Erlaube es in den Einstellungen, sonst lässt sich der QR-Code nicht lesen.";
        var cameras = (CameraManager)window.GetSystemService(Context.CameraService)!;
        var all = cameras.GetCameraIdList();
        T? Of<T>(string id, CameraCharacteristics.Key key) where T : class => cameras.GetCameraCharacteristics(id).Get(key) as T;
        if ((all.FirstOrDefault(c => Of<Java.Lang.Integer>(c, CameraCharacteristics.LensFacing!)?.IntValue() == (int)LensFacing.Back) ?? all.FirstOrDefault()) is not { } id) return "Dieses Gerät hat keine Kamera.";
        // Fein genug für den Code quer durchs Zimmer, klein genug, um viele Bilder je Sekunde zu lesen
        var sizes = Of<StreamConfigurationMap>(id, CameraCharacteristics.ScalerStreamConfigurationMap!)!.GetOutputSizes((int)ImageFormatType.Yuv420888)!;
        var size = sizes.MinBy(s => Math.Abs(s.Width * s.Height - 1280 * 720))!;
        return await new Scanner(window, accept, cameras, id, size, Of<Java.Lang.Integer>(id, CameraCharacteristics.SensorOrientation!)?.IntValue() ?? 90).done.Task;
    }

    Scanner(Start window, Func<string, bool> accept, CameraManager cameras, string id, Android.Util.Size size, int sensor)
    {
        (this.window, this.accept, this.cameras, this.id, this.size, this.sensor) = (window, accept, cameras, id, size, sensor);
        thread.Start();
        queue = new(thread.Looper!);
        reader = ImageReader.NewInstance(size.Width, size.Height, ImageFormatType.Yuv420888, 2);
        reader.SetOnImageAvailableListener(new Listener(Read), queue);

        page = new(window);
        page.SetBackgroundColor(Color.Black);
        picture = new(window);
        picture.Holder!.SetFixedSize(size.Width, size.Height);
        picture.Holder.AddCallback(this);
        page.AddView(picture, new FrameLayout.LayoutParams(1, 1, GravityFlags.Center));
        page.LayoutChange += (_, e) => Fit(e.Right - e.Left, e.Bottom - e.Top);

        int Dp(double points) => (int)(points * window.Resources!.DisplayMetrics!.Density);
        hint = new(window) { Text = "Halte die Kamera auf den QR-Code, den Folienheld am Rechner zeigt.", Gravity = GravityFlags.Center };
        hint.SetTextColor(Color.White);
        hint.SetTextSize(Android.Util.ComplexUnitType.Sp, 17);
        hint.SetTypeface(hint.Typeface, TypefaceStyle.Bold);
        var cancel = new Button(window) { Text = "Abbrechen" };
        cancel.SetAllCaps(false);
        cancel.SetTextSize(Android.Util.ComplexUnitType.Sp, 17);
        cancel.SetTextColor(Color.White);
        cancel.SetPadding(Dp(28), 0, Dp(28), 0);
        cancel.StateListAnimator = null;   // kein Schatten
        var round = new Android.Graphics.Drawables.GradientDrawable();
        round.SetColor(new Color(0, 0, 0, 140));
        round.SetCornerRadius(Dp(28));
        cancel.Background = round;
        var front = new FrameLayout(window);
        front.SetFitsSystemWindows(true);   // hält Text und Knopf von der Kameralinse und der Leiste unten fern
        var shade = new FrameLayout(window);
        shade.SetBackgroundColor(new Color(0, 0, 0, 140));
        shade.SetPadding(Dp(24), Dp(20), Dp(24), Dp(20));
        shade.AddView(hint, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        front.AddView(shade, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));
        front.AddView(cancel, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(56), GravityFlags.Bottom | GravityFlags.CenterHorizontal) { BottomMargin = Dp(24) });
        page.AddView(front, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        dialog = new(window, Android.Resource.Style.ThemeBlackNoTitleBar);
        dialog.SetContentView(page);
        dialog.DismissEvent += (_, _) => End();   // auch mit der Zurück-Geste
        cancel.Click += (_, _) => dialog.Dismiss();
        window.Left += dialog.Dismiss;   // Im Hintergrund nimmt Android der App die Kamera weg.
        dialog.Show();
    }

    /// Füllt die Seite, was übersteht, ist nicht zu sehen. Die Kamera liefert Breite mal Höhe, wie sie eingebaut ist, meist also quer.
    void Fit(int width, int height)
    {
        var turned = (sensor - 90 * (int)window.WindowManager!.DefaultDisplay!.Rotation) % 180 != 0;
        var (w, h) = turned ? (size.Height, size.Width) : (size.Width, size.Height);
        var scale = Math.Max((double)width / w, (double)height / h);
        var (right, down) = ((int)(w * scale), (int)(h * scale));
        if (picture.LayoutParameters is not { } now || now.Width == right && now.Height == down) return;
        picture.Post(() => picture.LayoutParameters = new FrameLayout.LayoutParams(right, down, GravityFlags.Center));
    }

    public void SurfaceCreated(ISurfaceHolder holder) { }
    public void SurfaceDestroyed(ISurfaceHolder holder) { }
    public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height)
    {
        if (opening || width != size.Width || height != size.Height) return;   // erst wenn die Fläche so groß ist wie das Bild
        opening = true;
        try { cameras.OpenCamera(id, new Opened(this), queue); }
        catch (Exception e) { Fail(e); }
    }

    void Show(CameraDevice opened)
    {
        camera = opened;
        if (done.Task.IsCompleted) { opened.Close(); return; }
        Surface[] to = [picture.Holder!.Surface!, reader.Surface!];
        var request = opened.CreateCaptureRequest(CameraTemplate.Preview);
        foreach (var surface in to) request.AddTarget(surface);
        request.Set(CaptureRequest.ControlAfMode!, (int)ControlAFMode.ContinuousPicture);
        opened.CreateCaptureSession(new SessionConfiguration((int)SessionType.Regular, [.. to.Select(s => new OutputConfiguration(s))], window.MainExecutor!, new Ready(this, request)));
    }

    void Read(ImageReader from)
    {
        using var image = from.AcquireLatestImage();
        if (image is null) return;
        string? text;
        try
        {
            var light = image.GetPlanes()![0];   // nur die Helligkeit, Farbe braucht ein QR-Code nicht
            var points = new byte[light.RowStride * image.Height];
            light.Buffer!.Get(points, 0, Math.Min(points.Length, light.Buffer.Remaining()));
            text = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(new PlanarYUVLuminanceSource(points, light.RowStride, image.Height, 0, 0, image.Width, image.Height, false))))?.Text;
        }
        finally { image.Close(); }
        if (text is null) return;
        window.RunOnUiThread(() =>
        {
            if (done.Task.IsCompleted) return;
            if (accept(text)) dialog.Dismiss(); else hint.Text = "Das ist kein QR-Code von Folienheld.";
        });
    }

    void Fail(Exception e) => window.RunOnUiThread(() =>
    {
        done.TrySetException(e);
        dialog.Dismiss();
    });

    void End()
    {
        done.TrySetResult(null);
        window.Left -= dialog.Dismiss;
        queue.Post(() =>   // Dort liest `Read` vielleicht noch im letzten Bild.
        {
            camera?.Close();
            reader.Close();
            thread.QuitSafely();
        });
    }

    sealed class Listener(Action<ImageReader> read) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        public void OnImageAvailable(ImageReader? reader) => read(reader!);
    }

    sealed class Opened(Scanner scanner) : CameraDevice.StateCallback
    {
        public override void OnOpened(CameraDevice camera)
        {
            try { scanner.Show(camera); }
            catch (Exception e) { scanner.Fail(e); }
        }
        public override void OnDisconnected(CameraDevice camera) => camera.Close();   // Eine andere App hat sie sich genommen.
        public override void OnError(CameraDevice camera, [GeneratedEnum] CameraError error)
        {
            camera.Close();
            scanner.Fail(new IOException($"Kamera: {error}"));
        }
    }

    sealed class Ready(Scanner scanner, CaptureRequest.Builder request) : CameraCaptureSession.StateCallback
    {
        public override void OnConfigured(CameraCaptureSession session)
        {
            if (scanner.done.Task.IsCompleted) return;
            try { session.SetRepeatingRequest(request.Build(), null, scanner.queue); }
            catch (Exception e) { scanner.Fail(e); }
        }
        public override void OnConfigureFailed(CameraCaptureSession session) => scanner.Fail(new IOException("Kamera: nicht eingestellt"));
    }
}
