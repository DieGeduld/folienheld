using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Folienheld;

/// Die App am Handy. Jedes System leitet davon ab und gibt mit, was es anders macht.
public class PhoneApp(IHandset handset) : Application
{
    public Remote Remote { get; } = new(handset);

    public override void Initialize()
    {
        Look.Apply(this);
        Name = "Folienheld";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IActivityApplicationLifetime android) android.MainViewFactory = () => new PhoneView(Remote, handset);   // für jedes Fenster eine neue
        else if (ApplicationLifetime is ISingleViewApplicationLifetime screen) screen.MainView = new PhoneView(Remote, handset);
        base.OnFrameworkInitializationCompleted();
        Remote.Wake();
    }
}

/// Alles, was das Handy zeigt. Welche Seite dran ist, folgt allein aus dem, was `Remote` weiß.
public sealed class PhoneView : UserControl
{
    readonly Remote remote;
    readonly IHandset handset;
    readonly ComputersPage computers;
    readonly ShowPage show;
    TopLevel? window;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    int pending;
    bool listing;   // Die Liste der Rechner ist offen, obwohl einer verbunden ist.
    PairingStep step;
    Guid from;

    public PhoneView(Remote remote, IHandset handset)
    {
        (this.remote, this.handset) = (remote, handset);
        void List(bool open) { listing = open; Refresh(); }
        computers = new(remote, handset, () => List(false));
        show = new(remote, handset, () => List(true));
        this.Tint(BackgroundProperty, "Sheet");
        ToolTip.SetServiceEnabled(this, false);   // Die Namen sind für Vorleseprogramme, am Finger störten sie.
        clock.Tick += (_, _) => Refresh();
        Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        remote.Changed += Soon;
        window = TopLevel.GetTopLevel(this);
        if (window is not null) window.BackRequested += GoBack;
        Refresh();
    }

    /// Android baut das Fenster manchmal neu. Dann gibt es auch diese Ansicht neu, und die alte darf nichts mehr tun.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        remote.Changed -= Soon;
        if (window is not null) window.BackRequested -= GoBack;
        clock.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    void GoBack(object? _, RoutedEventArgs e) => e.Handled = Content == show ? show.GoBack() : computers.GoBack();

    void Soon() { if (Interlocked.Exchange(ref pending, 1) == 0) Dispatcher.UIThread.Post(Refresh); }

    void Refresh()
    {
        pending = 0;
        var (before, other, pairing) = (step, remote.From != from, remote.Phone.Step is PairingStep.Waiting or PairingStep.Comparing);
        (step, from) = (remote.Phone.Step, remote.From);
        // Ist ein anderer Rechner dran, geht die Liste zu und seine Ansicht auf. Hat es nicht geklappt, bleibt sie offen, denn dort steht der
        // Grund. Nach dem Koppeln zeigt sie, dass es zum neuen Rechner geht.
        if (remote.State is null || other) listing = false;
        else if (step == PairingStep.Done && before != step) listing = remote.Phone.Wanted is not null;
        Control page = remote.State is null || pairing || listing ? computers : show;
        if (Content != page)
        {
            if (page == computers) computers.Open();
            Content = page;
        }
        if (page == show) show.Refresh();
        else computers.Refresh(listing);
        var showing = remote.State?.Phase == Phase.Showing;
        handset.Awake = remote.Online && showing;
        clock.IsEnabled = showing || pairing || !remote.Online;   // für die Uhr und für Hinweise, die erst nach einer Weile kommen
    }
}
