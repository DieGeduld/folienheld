using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Folienheld.Look;

namespace Folienheld;

/// Rechner koppeln, wechseln und entfernen. Steht auch da, solange keiner verbunden ist.
sealed class ComputersPage : UserControl
{
    /// Erst dann liegt es wohl an einer Erlaubnis. Ein iPhone verrät nicht, ob sie fehlt.
    static readonly TimeSpan Long = TimeSpan.FromSeconds(8);

    readonly Remote remote;
    readonly Action close;
    readonly IHandset handset;
    readonly string me;
    readonly TextBlock title = Text(size: 30, weight: FontWeight.Bold), number = Text(size: 72, weight: FontWeight.Bold), text = Text(size: 17), hint = Text(size: 15, color: "Quiet"), trouble = Text(size: 15, color: "Warn");
    readonly StackPanel list = new() { Spacing = 10 };
    readonly Button back, first, further, demo, cancel, allow, remove;
    readonly Control main, links;
    string listed = "";
    string? problem;
    bool closable, removing;
    Guid? tried, failed;   // Rechner, zu dem es gerade gehen soll, und der, bei dem das nicht geklappt hat

    public ComputersPage(Remote remote, IHandset handset, Action close)
    {
        (this.remote, this.close, this.handset, me) = (remote, close, handset, handset.Name);
        number.LetterSpacing = 10;
        number.HorizontalAlignment = HorizontalAlignment.Center;
        back = Way(Back);
        first = Parts.Round("Rechner koppeln", () => _ = Pair(), main: true);
        further = Parts.Round("Weiteren Rechner koppeln", () => _ = Pair());
        demo = Parts.Round("Ohne Rechner ausprobieren", () => _ = remote.StartDemo());
        cancel = Parts.Round("Abbrechen", remote.Phone.Cancel);
        allow = Parts.Round("Einstellungen öffnen", handset.OpenSettings);
        remove = Parts.Plain(Text("Rechner entfernen", 15, color: "Link"), () => Remove(true));
        links = About.Links(() => Read(true), 15, 44);
        Content = main = Page(back, title, text, number, hint, trouble, list, first, further, cancel, allow, demo, remove, links);
    }

    static ScrollViewer Page(params Control[] rows)
    {
        var all = new StackPanel { MaxWidth = 480, Spacing = 18, Margin = new(24, 32) };
        all.Children.AddRange(rows);
        return new() { Content = all };
    }

    /// Der Knopf „Zurück“ oben auf einer Seite
    static Button Way(Action action)
    {
        var way = Parts.Plain(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { Parts.Icon(Parts.Back, 20, 2.6, "Link"), Text("Zurück", 17, color: "Link") } }, action).Named("Zurück");
        (way.HorizontalAlignment, way.Margin) = (HorizontalAlignment.Left, new(-10, -20, 0, -8));
        return way;
    }

    void Read(bool licences) => Content = licences ? Page(Way(() => Read(false)), Text("Lizenzen", 30, FontWeight.Bold), About.Licences()) : main;

    async Task Pair()
    {
        try { problem = await remote.Pair(); }
        catch (Exception e)   // sonst sähe es aus, als täte der Knopf nichts
        {
            remote.Phone.Log?.Invoke($"Kamera: {e}");
            problem = "Die Kamera ließ sich nicht öffnen. Schließ Folienheld ganz und versuch es noch einmal.";
        }
        Refresh(closable);
    }

    /// Aufrufen, sobald die Seite wieder erscheint: Nichts soll vom letzten Mal übrig sein.
    public void Open() => (removing, tried, failed, problem, Content) = (false, null, null, null, main);

    /// Die Zurück-Geste von Android. false: Hier geht es nicht weiter zurück.
    public bool GoBack()
    {
        if (Content != main) Read(false);
        else if (cancel.IsVisible) remote.Phone.Cancel();
        else if (back.IsVisible) Back();
        else return false;
        return true;
    }

    void Remove(bool on)
    {
        removing = on;
        Refresh(closable);
    }

    /// Vom Entfernen zur Liste, von der Liste zum Rechner, der dran ist. Ein angefangener Wechsel ist damit abgesagt.
    void Back()
    {
        if (removing) { Remove(false); return; }
        remote.Stay();
        close();
    }

    /// `closable`: Dahinter liegt die Ansicht eines Rechners, zu der es zurückgeht.
    public void Refresh(bool closable)
    {
        this.closable = closable;
        var phone = remote.Phone;
        var known = phone.Known;
        if (tried is { } goal && phone.Wanted != goal)
        {
            tried = null;
            if (phone.Peer?.Id == goal) { close(); return; }
            failed = goal;
        }
        if (phone.Wanted is { } wish) (tried, failed) = (wish, null);
        removing &= known.Count > 0;

        var (waiting, comparing, none) = (phone.Step == PairingStep.Waiting, phone.Step == PairingStep.Comparing && phone.Asking is not null, known.Count == 0);
        var searching = !waiting && !comparing && !none && !remote.Online;
        var blocked = (searching || waiting) && remote.Lost > Long;
        var off = handset.BluetoothOff;
        var ways = off ? $"Bluetooth ist an deinem {me} aus. Schalte es ein, oder verbinde beide Geräte mit demselben WLAN." : "Beide Geräte brauchen dasselbe WLAN oder eingeschaltetes Bluetooth.";
        (string Title, string? Text, string? Hint) say = comparing ? ("Vergleiche die Zahl", $"Steht sie auch auf „{phone.Asking!.Name}“? Dann klicke dort auf „Ja, stimmt“.", null)
            : waiting ? ("Verbinde …", handset.Asks, blocked ? $"Das dauert. {ways} {handset.Missing}" : ways)
            : none ? ("Folienheld", $"Dein {me} steuert PowerPoint am Rechner: Folien, Notizen, Laserpointer und Mitarbeit.", $"Öffne Folienheld am Rechner. Dort erscheint ein QR-Code. Tippe dann hier auf „Rechner koppeln“ und halte die Kamera darauf.\n\n{ways}")
            : removing ? ("Rechner entfernen", "Danach kannst du ihn erst wieder steuern, wenn du ihn neu koppelst.", null)
            : searching ? ($"Suche {(known.FirstOrDefault(k => k.Id == tried) ?? known[0]).Name} …", $"Läuft Folienheld am Rechner? {ways}",
                blocked ? $"Nichts gefunden? {handset.Missing}" : null)
            : ("Rechner", known.Count > 1 ? $"Dein {me} steuert immer nur einen. Tippe auf einen anderen, um zu wechseln." : null, failed is null ? null : ways);
        title.Say(say.Title);
        text.Say(say.Text);
        hint.Say(say.Hint);
        hint.Tint(TextBlock.ForegroundProperty, waiting && off ? "Warn" : "Quiet");
        number.Say(comparing ? phone.Asking!.Number : null);
        trouble.Say(remote.TooOld ?? problem ?? (phone.Step == PairingStep.Failed ? "Das Koppeln hat nicht geklappt. Lass dir am Rechner einen neuen QR-Code zeigen und versuch es noch einmal." : null));

        cancel.IsVisible = waiting || comparing;
        list.IsVisible = links.IsVisible = !cancel.IsVisible;
        first.IsVisible = none && !cancel.IsVisible;
        further.IsVisible = remove.IsVisible = !none && !removing && !cancel.IsVisible;
        allow.IsVisible = problem is not null || blocked;
        back.IsVisible = (closable || removing) && !cancel.IsVisible;
        demo.IsVisible = !cancel.IsVisible && !removing && !remote.Online;
        List(known);
    }

    void List(IReadOnlyList<Pairing> known)
    {
        var phone = remote.Phone;
        var (peer, route) = (phone.Peer?.Id, phone.PeerRoute);
        (string Text, string Color) Status(Guid id) => id == peer ? (route == Route.Bluetooth ? "Verbunden über Bluetooth" : "Verbunden über WLAN", "Good")
            : id == tried ? ("Verbinde …", "Link")
            : id == failed ? ("Nicht erreichbar. Läuft Folienheld dort?", "Warn")
            : (peer is null || removing ? "Nicht verbunden" : "Zum Wechseln tippen", "Quiet");
        var now = $"{removing}|{string.Join('|', known.Select(k => $"{k.Id} {k.Name} {Status(k.Id)}"))}";
        if (now == listed) return;   // sonst verschwände ein Knopf unter dem Finger
        listed = now;
        list.Children.Clear();
        foreach (var k in known)
        {
            var (status, color) = Status(k.Id);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(k.Name, 17, FontWeight.SemiBold), Text(status, 14, color: color) } };
            if (removing)
            {
                list.Children.Add(new Border { CornerRadius = new(14), Padding = new(16, 10), Child = Row(names, Forget(k.Id)) }.Tint(Border.BackgroundProperty, "Page"));
                continue;
            }
            var row = Parts.Plain(k.Id == peer ? Row(names, Parts.Icon(Parts.Tick, 24, 2.6, "Good")) : names, () => Pick(k.Id)).Tint(BackgroundProperty, "Page").Named($"{k.Name}, {status}");
            (row.CornerRadius, row.Padding, row.HorizontalContentAlignment) = (new(14), new(16, 12), HorizontalAlignment.Stretch);
            list.Children.Add(row);
        }
    }

    /// Den verbundenen antippen heißt: bei ihm bleiben. Sonst schließt sich die Liste, sobald der gewählte da ist.
    void Pick(Guid id)
    {
        var here = remote.Phone.Peer?.Id == id;
        (tried, failed) = (here ? null : id, null);
        remote.Phone.Choose(id);
        if (here) close();
    }

    Button Forget(Guid id)
    {
        var forget = Parts.Small("Entfernen", () => { });
        forget.MinHeight = 44;
        forget.Click += (_, _) =>
        {
            var text = (TextBlock)forget.Content!;
            if (text.Text == "Wirklich?") { removing = false; remote.Phone.Forget(id); return; }
            text.Text = "Wirklich?";
            DispatcherTimer.RunOnce(() => text.Text = "Entfernen", TimeSpan.FromSeconds(4));
        };
        return forget;
    }
}
