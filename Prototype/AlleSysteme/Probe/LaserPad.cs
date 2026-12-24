using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Probe;

/// Folienbild mit Laserpointer, nach den Regeln der jetzigen iPhone-App (PointerSlide): Finger 200 ms halten und dabei
/// höchstens 12 Punkte bewegen → an; bewegen → Punkt folgt; loslassen → aus. Sendet 30-mal je Sekunde, auch bei ruhendem Finger.
public sealed class LaserPad : Panel
{
    static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(200), Interval = TimeSpan.FromSeconds(1 / 30.0);

    readonly Image image = new() { Stretch = Stretch.Fill };
    readonly Ellipse dot = new()
    {
        Width = 16, Height = 16, Fill = Brushes.Red, IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
    };
    readonly DispatcherTimer timer = new(DispatcherPriority.Input);
    Point start, finger;
    long lastSent;

    public double Aspect { get; set; } = 16.0 / 9;
    public bool Active { get; private set; }
    /// Position im Bild, jeweils 0 bis 1.
    public event Action<double, double>? Moved;
    public event Action? Activated, Lifted;

    public LaserPad()
    {
        Background = Brushes.Black;
        Children.Add(image);
        Children.Add(dot);
        timer.Tick += (_, _) => Tick();
    }

    public IImage? Slide { set => image.Source = value; }

    protected override Size MeasureOverride(Size available)
    {
        var width = Math.Min(available.Width, available.Height * Aspect);
        if (!double.IsFinite(width)) width = 640;
        var size = new Size(width, width / Aspect);
        base.MeasureOverride(size);
        return size;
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
        if (Active) { ShowDot(); if (Stopwatch.GetElapsedTime(lastSent) >= Interval) Send(); }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer.IsPrimary) Release();
    }

    /// Auch wenn das System die Berührung abbricht (Anruf, Mitteilungszentrale), geht der Punkt aus.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer.IsPrimary) Release();
    }

    void Tick()
    {
        if (!Active)
        {
            if (Point.Distance(start, finger) >= 12) { timer.Stop(); return; }   // gewischt statt gehalten
            Active = true;
            timer.Interval = Interval;
            Activated?.Invoke();
            ShowDot();
        }
        Send();   // die letzte Position kommt so auch dann an, wenn der Finger liegen bleibt
    }

    public void Release()
    {
        timer.Stop();
        dot.IsVisible = false;
        if (!Active) return;
        Active = false;
        Lifted?.Invoke();
    }

    void ShowDot()
    {
        dot.Margin = new Thickness(finger.X - 8, finger.Y - 8, 0, 0);
        dot.IsVisible = true;
    }

    void Send()
    {
        if (Bounds.Width <= 0) return;
        lastSent = Stopwatch.GetTimestamp();
        Moved?.Invoke(finger.X / Bounds.Width, finger.Y / Bounds.Height);
    }
}
