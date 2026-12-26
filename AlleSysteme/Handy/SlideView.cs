using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Folienheld;

/// Ein Folienbild im richtigen Seitenverhältnis, oder die Nummer, solange es fehlt. Entpackt wird es im Hintergrund und höchstens `width` breit:
/// In voller Größe braucht jedes rund 4 MB.
sealed class SlideView : Border
{
    readonly int width;
    readonly Image image = new() { Stretch = Stretch.Fill };
    readonly TextBlock number = Look.Text(size: 20, color: "Quiet");
    byte[]? shown;
    double aspect = 16.0 / 9;

    public SlideView(int width = int.MaxValue)
    {
        this.width = width;
        (CornerRadius, ClipToBounds) = (new(6), true);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        Child = new Panel { Children = { number, image } };
        this.Tint(BackgroundProperty, "Seat");
    }

    public void Show(Remote remote, int slide)
    {
        if (remote.Deck is { } deck && deck.Aspect != aspect) { aspect = deck.Aspect; InvalidateMeasure(); }
        number.Text = slide.ToString();
        var jpeg = remote.Picture(slide);
        if (ReferenceEquals(jpeg, shown)) return;
        shown = jpeg;
        if (jpeg is null) Put(null);
        else _ = Load(jpeg);   // Bis es so weit ist (rund 10 ms), bleibt das alte Bild stehen. Sonst flackerte es beim Blättern.
    }

    async Task Load(byte[] jpeg)
    {
        Bitmap? ready = null;
        try
        {
            ready = await Task.Run(() =>
            {
                using var data = new MemoryStream(jpeg);
                return width == int.MaxValue ? new Bitmap(data) : Bitmap.DecodeToWidth(data, width);
            });
        }
        catch (Exception) { }   // unlesbar: Dann steht die Nummer da
        if (ReferenceEquals(jpeg, shown)) Put(ready);
        else ready?.Dispose();
    }

    void Put(Bitmap? now)
    {
        var old = image.Source as Bitmap;
        image.Source = now;
        old?.Dispose();   // Auf den Speicherbereiniger zu warten, wäre bei Bildern zu spät.
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        shown = null;
        Put(null);
    }

    protected override Size MeasureOverride(Size available)
    {
        var wide = Math.Min(available.Width, available.Height * aspect);
        if (!double.IsFinite(wide)) wide = 320;
        var size = new Size(wide, wide / aspect);
        base.MeasureOverride(size);
        return size;
    }
}

/// Die aktuelle Folie mit Laserpointer, nach den Regeln der jetzigen iPhone-App: Finger 0,2 s halten und dabei höchstens 12 Punkte bewegen, dann ist
/// er an und folgt dem Finger. Loslassen schaltet ihn aus, ein schnelles Wischen löst nichts aus.
sealed class LaserPad : Panel
{
    static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(200), Interval = TimeSpan.FromSeconds(1 / 30.0);

    readonly Remote remote;
    readonly Action tap;
    readonly Border dot = new()
    {
        Name = "Laserpunkt", Width = 16, Height = 16, CornerRadius = new(8), Background = Brushes.Red, BoxShadow = BoxShadows.Parse("0 0 8 1 Red"), IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
    };
    readonly DispatcherTimer timer = new(DispatcherPriority.Input);
    Point start, finger;
    long lastSent;
    bool on;

    public LaserPad(Remote remote, Action tap, Control slide)
    {
        (this.remote, this.tap) = (remote, tap);
        (Background, ClipToBounds) = (Brushes.Transparent, true);
        Children.AddRange([slide, dot]);
        timer.Tick += (_, _) => Tick();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.Pointer.IsPrimary) return;   // zweiter Finger
        e.Pointer.Capture(this);
        start = finger = e.GetPosition(this);
        timer.Interval = Hold;
        timer.Start();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!e.Pointer.IsPrimary || !timer.IsEnabled) return;
        finger = e.GetPosition(this);
        if (!on) return;
        Draw();
        if (Stopwatch.GetElapsedTime(lastSent) >= Interval) Send();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer.IsPrimary) Release();
    }

    /// Auch wenn das System die Berührung abbricht, etwa bei einem Anruf, geht der Punkt aus.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer.IsPrimary) Release();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Release();
    }

    void Tick()
    {
        if (!on)
        {
            if (Point.Distance(start, finger) >= 12) { timer.Stop(); return; }   // gewischt statt gehalten
            on = true;
            timer.Interval = Interval;
            tap();
            Draw();
        }
        Send();   // auch bei ruhendem Finger, sonst ginge der Punkt am Rechner nach 1 s aus
    }

    /// Auch wenn die Verbindung abreißt: Sonst liefe der Punkt nach dem Verbinden an der alten Stelle weiter.
    public void Release()
    {
        timer.Stop();
        dot.IsVisible = false;
        if (!on) return;
        on = false;
        remote.Send(new LaserOff());
    }

    void Draw()
    {
        dot.Margin = new(finger.X - 8, finger.Y - 8, 0, 0);
        dot.IsVisible = true;
    }

    void Send()
    {
        if (Bounds.Width <= 0) return;
        lastSent = Stopwatch.GetTimestamp();
        remote.Send(new Laser(finger.X / Bounds.Width, finger.Y / Bounds.Height));
    }
}
