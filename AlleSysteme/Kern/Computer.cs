using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Folienheld;

/// Ein Handy in Bluetooth-Reichweite. `Open` verbindet sich.
public sealed record Nearby(string Address, Func<CancellationToken, Task<Wire>> Open);

/// Rechner-Seite: sucht das Handy auf allen Wegen gleichzeitig und verbindet sich nach jedem Abbruch von selbst neu.
public sealed class Computer(string name, byte[]? saved, Action<byte[]> save, int port = Phone.Port) : Device(name, saved, save)
{
    static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5), AnswerLife = TimeSpan.FromMinutes(2), HeadStart = TimeSpan.FromSeconds(1.5);

    CancellationTokenSource situation = new();
    CancellationTokenSource? pairing;
    bool radioAtOnce;
    long wlanAgain;   // vorher lohnt der Wechsel von Bluetooth ins WLAN nicht
    readonly ConcurrentDictionary<Guid, long> elsewhere = new();   // bis wann gilt, was `Elsewhere` sagt

    /// Von Hand eingetippte Adresse des Handys, falls das Netz die Suche unterdrückt.
    public IPAddress? Typed { get; set { field = value; Rethink(); } }
    /// Meldet laufend Handys mit unserem Bluetooth-Dienst. Kommt von der App, weil jedes System das anders macht.
    public Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth { get; init; }
    internal Func<List<(IPAddress Address, IPAddress? Gateway)>> Networks { get; init; } = Finder.Networks;
    /// Inhalt des QR-Codes, solange einer gilt
    public string? Code { get; private set; }

    /// Bedient dieses Handy gerade einen anderen Rechner? Weiß man nur, solange wir selbst keines haben. `Changed` kommt auch, wenn es sich ändert.
    public bool Elsewhere(Guid phone) => elsewhere.TryGetValue(phone, out var until) && Environment.TickCount64 < until;

    /// Hält die Verbindung, bis `ct` endet. Einmal aufrufen und laufen lassen.
    public Task Run(CancellationToken ct) => Task.Run(() => Loop(ct), CancellationToken.None);

    async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var round = CancellationTokenSource.CreateLinkedTokenSource(ct, Volatile.Read(ref situation).Token);   // vor Goal(), sonst ginge eine Änderung dazwischen verloren
            var wanted = Wanted;
            var (known, everywhere) = Goal(wanted);
            if (known.Count == 0) await Task.Delay(TimeSpan.FromSeconds(10), round.Token).ContinueWith(_ => { }, TaskScheduler.Default);
            else
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(round.Token);
                if (wanted is not null) patience.CancelAfter(TimeSpan.FromSeconds(15));
                if (await Connect(known, everywhere, patience.Token) is var (link, peer)) _ = Adopt(link, peer);
                else if (wanted is { } w && !round.IsCancellationRequested) GiveUp(w);
            }
        }
        if (Current?.Link is { } last) await last.Finish();
    }

    /// Wen wir jetzt suchen: das gewünschte Handy, ohne Verbindung jedes bekannte, über Bluetooth weiter dasselbe im WLAN, sonst keines.
    (IReadOnlyList<Pairing>, bool Everywhere) Goal(Guid? wanted) => Current switch
    {
        var c when wanted is { } w && c?.Peer.Id != w => ([.. Known.Where(k => k.Id == w)], true),
        null => (Known, true),
        var (link, peer) when link.Wire.Route == Route.Bluetooth && Environment.TickCount64 >= wlanAgain => ([.. Known.Where(k => k.Id == peer.Id)], false),
        _ => ([], false)
    };

    private protected override void Notify()
    {
        Rethink();
        base.Notify();
    }

    void Rethink() => _ = Interlocked.Exchange(ref situation, new()).CancelAsync();

    private protected override void Ended(Route route, End end)
    {
        radioAtOnce = route == Route.Bluetooth || end != End.Farewell;   // das WLAN taugt gerade nicht oder war nie da
        if (route == Route.Wlan && end != End.Farewell) DistrustWlan();
        base.Ended(route, end);
    }

    /// Schlechtes WLAN risse die Verbindung sonst immer wieder aus dem gut laufenden Bluetooth.
    void DistrustWlan() => wlanAgain = Environment.TickCount64 + 60_000;

    /// Befehle, die über die alte Verbindung noch unterwegs sind, kommen vor denen der neuen an.
    private protected override Task Retire(Link old, bool samePeer) => old.Finish();

    async Task<(Link, Pairing)?> Connect(IReadOnlyList<Pairing> known, bool everywhere, CancellationToken ct)
    {
        if (await Search(known, null, everywhere, ct) is not { } phone) return null;
        try
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(3));   // ohne `ct`: Kurz vor dem Ziel hält uns nichts mehr auf
            await phone.Link.Say(Me());
            if (await phone.Link.Hear(patience.Token) is not Ready) throw new InvalidDataException("kein Ready");
            elsewhere.TryRemove(phone.Peer!.Id, out _);
            return (phone.Link, phone.Peer with { Name = Clean(phone.Hello.Name), Address = Address(phone) ?? phone.Peer.Address });
        }
        catch (Exception e)
        {
            Log?.Invoke($"{phone.Hello.Name} hat es sich anders überlegt: {e.Message}");
            if (Address(phone) is not null) DistrustWlan();
            phone.Link.Close();
            await Task.Delay(500, CancellationToken.None);
            return null;
        }
    }

    static string? Address(Contact phone) => phone.Link.Wire is { Route: Route.Wlan } wire ? wire.Address : null;

    /// Fragt auf allen Wegen jedes Handy in Reichweite, bis eines den Schlüssel kennt. Nur dieses eine darf mehr von uns hören.
    async Task<Contact?> Search(IReadOnlyList<Pairing> known, PairingCode? code, bool everywhere, CancellationToken ct)
    {
        var done = CancellationTokenSource.CreateLinkedTokenSource(ct);   // ohne `using`: Fragen, die noch laufen, hängen daran
        var since = Stopwatch.GetTimestamp();
        var next = new Dictionary<string, (long At, int Refusals)>();
        Contact? won = null;
        var told = new HashSet<string>();

        // Was die Suche aufhält, einmal je Suche: Jede Sekunde dasselbe füllte das Protokoll.
        void Tell(string what) { lock (told) if (told.Add(what)) Log?.Invoke(what); }

        // Erst zügig, nach einer Weile gemächlich: Der Rechner sucht womöglich den ganzen Tag. Beim Koppeln wartet jemand davor.
        // Läuft es schon über Bluetooth, eilt das WLAN nicht.
        bool Hurry() => code is not null || Stopwatch.GetElapsedTime(since).TotalSeconds < 15;
        TimeSpan Pause() => TimeSpan.FromSeconds(!everywhere ? 3 : Hurry() ? 0.25 : 1);

        async Task Ask(string address, double patience, Func<CancellationToken, Task<Wire>> open, bool radio = false)
        {
            int refusals;
            double rest = 0;
            lock (next)
            {
                if (next.TryGetValue(address, out var n) && n.At > Environment.TickCount64) return;
                next[address] = (long.MaxValue, refusals = n.Refusals);
            }
            Wire? wire = null;
            try
            {
                using var end = CancellationTokenSource.CreateLinkedTokenSource(done.Token);
                end.CancelAfter(TimeSpan.FromSeconds(patience));
                wire = await open(end.Token);
                end.CancelAfter(TimeSpan.FromSeconds(2.5));   // Über Bluetooth nimmt ein Handy die Verbindung auch an, wenn seine App schläft, und schweigt dann.
                var phone = await Greeting.Ask(wire, known, code, end.Token);
                if (phone is null) rest = code is null ? Math.Min(10, 1 << Math.Min(refusals++, 4)) : 0.5;   // fremdes Handy immer seltener fragen, beim Koppeln auf das Lesen des Codes warten
                else if (phone.Hello.Busy)
                {
                    rest = 2;
                    Tell($"{phone.Hello.Name} bleibt bei einem anderen Rechner");
                    if (phone.Peer is { } who) Taken(who.Id);
                }
                else if (!Fits(phone.Hello))
                {
                    await phone.Link.Say(Me());   // damit es auch das Handy erfährt
                    rest = 10;
                }
                else if (Interlocked.CompareExchange(ref won, phone, null) is null)
                {
                    wire = null;   // bleibt offen
                    await done.CancelAsync();
                }
            }
            catch (Exception e)   // nicht erreichbar, zu spät, stumm oder fremdes Programm
            {
                if (radio && !done.IsCancellationRequested) Tell($"Bluetooth: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");   // Im WLAN ist das der Normalfall.
            }
            wire?.Dispose();
            lock (next) next[address] = (Environment.TickCount64 + (long)(Math.Max(rest, Pause().TotalSeconds) * 1000), refusals);
        }

        Task AskWlan(IPAddress ip) => Ask(ip.ToString(), 2.5, async ct =>
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                using var soon = CancellationTokenSource.CreateLinkedTokenSource(ct);
                soon.CancelAfter(1000);
                await socket.ConnectAsync(ip, port, soon.Token);
                return Wire.From(socket);
            }
            catch { socket.Dispose(); throw; }
        });

        async Task Forever(Func<Task> round)
        {
            while (!done.IsCancellationRequested)
            {
                try { await round(); await Task.Delay(Pause(), done.Token); }
                catch (OperationCanceledException) { }
                catch (Exception e) { Tell($"Suche: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}"); await Task.Delay(1000, CancellationToken.None); }
            }
        }

        // Bonjour findet jedes Handy, die letzte Adresse ist nur schneller. Ein Rechner im Klassenzimmer kennt womöglich hundert.
        var addresses = known.Take(5).Select(k => k.Address is { } a && IPAddress.TryParse(a, out var ip) ? ip : null).Append(Typed).OfType<IPAddress>().Distinct().ToList();
        long gatewayAgain = 0;
        List<Task> ways = [.. addresses.Select(ip => Forever(() => AskWlan(ip))), Forever(async () =>
        {
            var networks = Networks();
            // Ist das Handy selbst der Hotspot, ist es für den Rechner das Standardgateway. Meist ist das aber ein Router, deshalb selten fragen.
            if (Environment.TickCount64 >= gatewayAgain)
            {
                gatewayAgain = Environment.TickCount64 + (Hurry() ? 2_000 : 10_000);
                foreach (var gateway in networks.Select(n => n.Gateway).OfType<IPAddress>().Distinct()) _ = AskWlan(gateway);
            }
            await Finder.Browse(networks.Select(n => n.Address), TimeSpan.FromSeconds(1), ip => _ = AskWlan(ip), done.Token);
        })];
        if (everywhere && Bluetooth is not null && (code is not null || Step is not (PairingStep.Waiting or PairingStep.Comparing))) ways.Add(Task.Run(() => Forever(async () =>   // beim Koppeln gehört der Funk der Kopplung
        {
            if (!radioAtOnce && code is null) await Task.Delay(HeadStart, done.Token);
            await foreach (var phone in Bluetooth(done.Token)) await Ask(phone.Address, 12, phone.Open, radio: true);   // nacheinander: Bluetooth verbindet sich ungern zu mehreren zugleich
        })));
        await Task.Delay(Timeout.Infinite, done.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        await Task.WhenAny(Task.WhenAll(ways), Task.Delay(2000, CancellationToken.None));   // Hängt der Bluetooth-Dienst von Windows, kommt ein Aufruf dort nie zurück
        return Interlocked.CompareExchange(ref won, Nobody, null);   // wer jetzt noch antwortet, kommt zu spät
    }

    /// Wir fragen alle 2 s nach. Bleibt die Antwort 8 s lang aus, ist es dort fertig oder die App am Handy zu.
    void Taken(Guid phone)
    {
        const int valid = 8000;
        elsewhere[phone] = Environment.TickCount64 + valid;
        base.Notify();   // ohne `Rethink`: Die Suche soll weiterlaufen.
        _ = Task.Delay(valid + 100).ContinueWith(_ => base.Notify(), TaskScheduler.Default);
    }

    static readonly Contact Nobody = new(null!, null!, null, []);

    /// Zeigt einen QR-Code (`Code`) und koppelt das Handy, das ihn liest. Nach einer Ablehnung kommt ein neuer Code, denn jeder gilt für ein Handy.
    public void Pair()
    {
        pairing?.Cancel();
        var stop = pairing = new();
        _ = Task.Run(() => PairUntil(stop));
    }

    /// Hört mit dem Koppeln auf.
    public void StopPairing() => pairing?.Cancel();

    /// Antwort des Benutzers: Zeigen beide Geräte dieselbe Zahl? Sie gehört zu genau dieser Frage. Kam inzwischen eine neue, etwa von einem
    /// fremden Handy, darf ein später Klick sie nicht bestätigen.
    public void Answer(Asking question, bool same) => question.Answer.TrySetResult(same);

    async Task PairUntil(CancellationTokenSource stop)
    {
        var paired = false;
        while (!paired && !stop.IsCancellationRequested)
        {
            stop.CancelAfter(CodeLife);
            var code = PairingCode.New();
            (Code, Step) = (code.Text, PairingStep.Waiting);
            Notify();
            var phone = await Search([], code, everywhere: true, stop.Token);
            stop.CancelAfter(Timeout.InfiniteTimeSpan);             // für das Vergleichen gilt AnswerLife
            if (pairing != stop) { phone?.Link.Close(); return; }   // schon durch einen neuen Aufruf ersetzt
            Code = null;
            if (phone is not null) paired = await Compare(phone, stop.Token);
        }
        if (pairing != stop) return;
        (Code, Step) = (null, paired ? PairingStep.Done : PairingStep.None);
        Notify();
    }

    async Task<bool> Compare(Contact phone, CancellationToken ct)
    {
        var same = false;
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
            patience.CancelAfter(AnswerLife);
            await phone.Link.Say(Me());
            if (await phone.Link.Hear(patience.Token) is not Ready) throw new InvalidDataException("kein Ready");
            var question = new Asking(Clean(phone.Hello.Name), Secrets.Number(phone.Secret));
            (Step, Asking) = (PairingStep.Comparing, question);
            Notify();
            var gone = phone.Link.Hear(patience.Token);   // meldet sich erst, wenn das Handy auflegt oder die Zeit um ist
            same = await Task.WhenAny(question.Answer.Task, gone) == question.Answer.Task && question.Answer.Task.Result;
            if (same)
            {
                radioAtOnce = Address(phone) is null;
                Remember(phone.Hello, phone.Secret, Address(phone));
                await phone.Link.Say(new Paired());
                await Task.WhenAny(gone, Task.Delay(2000, CancellationToken.None));   // das Handy legt auf, sobald es das gelesen hat
            }
            _ = gone.ContinueWith(t => t.Exception, TaskScheduler.Default);
        }
        catch (Exception e) { Log?.Invoke($"Kopplung: {e.Message}"); }
        phone.Link.Close();
        Asking = null;
        return same;
    }
}
