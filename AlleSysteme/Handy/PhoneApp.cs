using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
        if (ApplicationLifetime is ISingleViewApplicationLifetime screen) screen.MainView = new PhoneView(Remote, handset);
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
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    int pending;
    bool listing;   // Die Liste der Rechner ist offen, obwohl einer verbunden ist.
    PairingStep step;

    public PhoneView(Remote remote, IHandset handset)
    {
        (this.remote, this.handset) = (remote, handset);
        void List(bool open) { listing = open; Refresh(); }
        computers = new(remote, handset, () => List(false));
        show = new(remote, handset, () => List(true));
        this.Tint(BackgroundProperty, "Sheet");
        ToolTip.SetServiceEnabled(this, false);   // Die Namen sind für Vorleseprogramme, am Finger störten sie.
        remote.Changed += () => { if (Interlocked.Exchange(ref pending, 1) == 0) Dispatcher.UIThread.Post(Refresh); };
        clock.Tick += (_, _) => Refresh();
        Refresh();
    }

    void Refresh()
    {
        pending = 0;
        var (before, pairing) = (step, remote.Phone.Step is PairingStep.Waiting or PairingStep.Comparing);
        step = remote.Phone.Step;
        if (remote.State is null || step == PairingStep.Done && before != step) listing = false;   // Hat es nicht geklappt, bleibt sie offen, denn dort steht der Grund.
        Control page = remote.State is null || pairing || listing ? computers : show;
        if (Content != page) Content = page;
        if (page == show) show.Refresh();
        else computers.Refresh(listing);
        var showing = remote.State?.Phase == Phase.Showing;
        handset.Awake = remote.Online && showing;
        clock.IsEnabled = showing || !remote.Online;   // für die Uhr und für Hinweise, die erst nach einer Weile kommen
    }
}
