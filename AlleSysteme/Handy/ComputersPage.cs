using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Folienheld.Look;

namespace Folienheld;

/// Rechner koppeln, wechseln und vergessen. Steht auch da, solange keiner verbunden ist.
sealed class ComputersPage : UserControl
{
    /// Erst dann liegt es wohl an einer Erlaubnis. iOS verrät nicht, ob sie fehlt.
    static readonly TimeSpan Long = TimeSpan.FromSeconds(8);

    readonly Remote remote;
    readonly string me;
    readonly TextBlock title = Text(size: 30, weight: FontWeight.Bold), number = Text(size: 72, weight: FontWeight.Bold), text = Text(size: 17), hint = Text(size: 15, color: "Quiet"), trouble = Text(size: 15, color: "Warn");
    readonly StackPanel list = new() { Spacing = 10 };
    readonly Button pair, demo, cancel, allow, done;
    string listed = "";
    string? problem;

    public ComputersPage(Remote remote, IHandset handset, Action close)
    {
        (this.remote, me) = (remote, handset.Name);
        number.LetterSpacing = 10;
        number.HorizontalAlignment = HorizontalAlignment.Center;
        pair = Parts.Round("Rechner koppeln", () => _ = Pair(), main: true);
        demo = Parts.Round("Ohne Rechner ausprobieren", () => _ = remote.StartDemo());
        cancel = Parts.Round("Abbrechen", remote.Phone.Cancel);
        allow = Parts.Round("Einstellungen öffnen", handset.OpenSettings);
        done = Parts.Round("Fertig", close);
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                MaxWidth = 480, Spacing = 18, Margin = new(24, 32),
                Children = { title, text, number, hint, trouble, list, pair, cancel, allow, done, demo }
            }
        };
    }

    async Task Pair()
    {
        try { problem = await remote.Pair(); }
        catch (Exception e)   // sonst sähe es aus, als täte der Knopf nichts
        {
            remote.Phone.Log?.Invoke($"Kamera: {e}");
            problem = "Die Kamera ließ sich nicht öffnen. Schließ Folienheld ganz und versuch es noch einmal.";
        }
        Refresh(done.IsVisible);
    }

    public void Refresh(bool closable)
    {
        var phone = remote.Phone;
        var known = phone.Known;
        var (waiting, comparing, first) = (phone.Step == PairingStep.Waiting, phone.Step == PairingStep.Comparing && phone.Asking is not null, known.Count == 0);
        var searching = !waiting && !comparing && !first && !remote.Online;
        var blocked = (searching || waiting) && remote.Lost > Long;
        const string ways = "Beide Geräte brauchen dasselbe WLAN oder eingeschaltetes Bluetooth.", permission = "Vielleicht fehlt die Erlaubnis für das lokale Netzwerk oder für Bluetooth.";
        (string Title, string? Text, string? Hint) say = comparing ? ("Vergleiche die Zahl", $"Steht sie auch auf „{phone.Asking!.Name}“? Dann klicke dort auf „Ja, stimmt“.", null)
            : waiting ? ("Verbinde …", $"Fragt dein {me} jetzt nach dem lokalen Netzwerk und nach Bluetooth? Erlaube beides, sonst findet dich der Rechner nicht.", blocked ? $"Das dauert. {ways} {permission}" : null)
            : first ? ("Folienheld", $"Dein {me} steuert PowerPoint am Rechner: Folien, Notizen, Laserpointer und Mitarbeit.", "Öffne Folienheld am Rechner. Dort erscheint ein QR-Code. Tippe dann hier auf „Rechner koppeln“ und halte die Kamera darauf.")
            : searching ? ($"Suche {known[0].Name} …", $"Läuft Folienheld am Rechner? {ways}",
                blocked ? $"Nichts gefunden? {permission}" : null)
            : ("Rechner", null, null);
        title.Say(say.Title);
        text.Say(say.Text);
        hint.Say(say.Hint);
        number.Say(comparing ? phone.Asking!.Number : null);
        trouble.Say(remote.TooOld ?? problem ?? (phone.Step == PairingStep.Failed ? "Das Koppeln hat nicht geklappt. Lass dir am Rechner einen neuen QR-Code zeigen und versuch es noch einmal." : null));

        cancel.IsVisible = waiting || comparing;
        list.IsVisible = pair.IsVisible = !cancel.IsVisible;
        pair.Content = first ? "Rechner koppeln" : "Weiteren Rechner koppeln";
        allow.IsVisible = problem is not null || blocked;
        done.IsVisible = closable;
        demo.IsVisible = !cancel.IsVisible && !remote.Online;
        List(known);
    }

    void List(IReadOnlyList<Pairing> known)
    {
        var (phone, now) = (remote.Phone, "");
        foreach (var k in known) now += $"{k.Id} {k.Name} {(k.Id == phone.Peer?.Id ? phone.PeerRoute : null)}|";
        now += phone.Peer is null;
        if (now == listed) return;   // sonst verschwände ein Knopf unter dem Finger
        listed = now;
        list.Children.Clear();
        foreach (var k in known)
        {
            var here = k.Id == phone.Peer?.Id;
            var forget = Parts.Small("Vergessen", () => { });
            forget.Click += (_, _) =>
            {
                var text = (TextBlock)forget.Content!;
                if (text.Text == "Wirklich?") { phone.Forget(k.Id); return; }
                text.Text = "Wirklich?";   // Danach muss man neu koppeln.
                DispatcherTimer.RunOnce(() => text.Text = "Vergessen", TimeSpan.FromSeconds(4));
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (!here && phone.Peer is not null) buttons.Children.Add(Parts.Small("Wechseln", () => phone.Choose(k.Id)));
            buttons.Children.Add(forget);
            foreach (var b in buttons.Children) b.MinHeight = 44;
            var status = Text(here ? phone.PeerRoute == Route.Bluetooth ? "Verbunden über Bluetooth" : "Verbunden über WLAN" : "Nicht verbunden", 14, color: here ? "Good" : "Quiet");
            list.Children.Add(new Border { CornerRadius = new(14), Padding = new(16, 10), Child = Row(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(k.Name, 17, FontWeight.SemiBold), status } }, buttons) }.Tint(Border.BackgroundProperty, "Page"));
        }
    }
}
