using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Folienheld;

/// Handy-Seite: wartet auf den Rechner. So herum, weil Windows ohne Adminrechte keine eingehenden Verbindungen zulässt.
/// Bedient immer nur einen Rechner. Meldet sich derselbe neu, ersetzt die neue Verbindung die alte.
public sealed class Phone(string name, byte[]? saved, Action<byte[]> save, int port = Phone.Port) : Device(name, saved, save)
{
    public const int Port = 47810;
    const int MaxStrangers = 4;
    static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(2);
    /// So lange wartet jeder andere Rechner, damit der bisherige wiederkommen kann. Nach einem Abriss braucht er über Bluetooth einige Sekunden,
    /// bei der Rückkehr in die App höchstens 1,6. Länger soll nicht warten, wer inzwischen in einem anderen Raum steht.
    static readonly TimeSpan AfterLoss = TimeSpan.FromSeconds(8), AfterReturn = TimeSpan.FromSeconds(5);
    /// So lange gilt ein Wunsch. Ein Versuch über Bluetooth kann 12 s dauern, ein zweiter soll noch hineinpassen. Endlos darf er nicht gelten:
    /// Sonst spränge das Handy Minuten später mitten in der Stunde zu einem Rechner, der gerade erst auftaucht.
    internal TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(20);

    /// Macht den Anschluss im WLAN auffindbar, bis man das Ergebnis freigibt. Android gibt es vor, auf Apple-Geräten macht es der Kern selbst.
    public static Func<int, IDisposable>? Announce { get; set; }

    CancellationTokenSource? awake, scan, wish;
    bool used;       // Seit dem Start der App war schon ein Rechner verbunden.
    long reserved;   // bis dahin gehört das Handy dem zuletzt benutzten
    Task listening = Task.CompletedTask;
    PairingCode? code;
    readonly ConcurrentDictionary<string, int> strangers = new();   // je Adresse, wie viele sich noch nicht ausgewiesen haben

    /// Beim Öffnen der App und bei jeder Rückkehr, denn einer schlafenden App nimmt iOS den wartenden Anschluss weg.
    public void Start()
    {
        awake?.Cancel();
        awake = new();
        if (used) reserved = Environment.TickCount64 + (long)AfterReturn.TotalMilliseconds;
        var (before, token) = (listening, awake.Token);
        listening = Task.Run(() => Listen(before, token));   // Task.Run, hier und anderswo: sonst liefe alles Weitere auf dem Thread der Oberfläche
        Notify();
    }

    /// Beim Verlassen der App. Abwarten (höchstens 0,5 s), sonst merkt es der Rechner erst nach 4 s.
    public Task Stop()
    {
        awake?.Cancel();
        awake = null;
        Notify();
        return Current?.Link is { } link ? Task.Run(link.Finish) : Task.CompletedTask;
    }

    /// Ob das Handy gerade über Bluetooth auffindbar sein soll. Die App richtet sich danach, bei jedem `Changed` neu. Im Hintergrund nicht:
    /// Ein Rechner verbände sich mit der schlafenden App und wartete vergeblich. Und nicht, solange schon eine Verbindung über Bluetooth
    /// läuft: Sonst fragte ein Rechner, der ein zweites Handy koppelt, auch dieses und störte es. Außer ein anderer Rechner soll es finden,
    /// weil gerade sein Code gelesen, er gekoppelt oder er gewählt ist.
    public bool Findable => awake is not null && (PeerRoute != Route.Bluetooth || Step == PairingStep.Waiting || Wanted is not null);

    /// Liest den Inhalt eines QR-Codes. false: kein Code von Folienheld, oder `Outdated`. Danach meldet sich der Rechner, siehe `Step`.
    public bool Scan(string text)
    {
        if (PairingCode.Parse(text) is not { } c)
        {
            if (PairingCode.Newer(text)) TooOld();
            return false;
        }
        Cancel();
        var cancelled = new CancellationTokenSource();
        lock (gate) (code, scan, Step) = (c, cancelled, PairingStep.Waiting);
        _ = Task.Run(() => Expire(c, cancelled.Token));
        Notify();
        return true;
    }

    /// Bricht die Kopplung ab.
    public void Cancel()
    {
        scan?.Cancel();
        lock (gate) (code, Step) = (null, PairingStep.None);
        Notify();
    }

    async Task Expire(PairingCode c, CancellationToken cancelled)
    {
        await Task.Delay(CodeLife, cancelled).ContinueWith(_ => { }, TaskScheduler.Default);
        lock (gate)
        {
            if (!ReferenceEquals(code, c)) return;
            (code, Step) = (null, PairingStep.Failed);
        }
        Notify();
    }

    /// Wartet auf Rechner, bis Stop() kommt. Ist der Anschluss belegt oder nimmt ihn das System weg, versucht es weiter.
    async Task Listen(Task before, CancellationToken awake)
    {
        await before;   // der vorige muss den Anschluss erst freigeben
        while (!awake.IsCancellationRequested)
        {
            using var listener = new TcpListener(IPAddress.Any, port);   // ponytail: nur IPv4; IPv6 ergänzen, falls ein Schulnetz nur das bietet
            try
            {
                listener.Start();
                using var found = Announce?.Invoke(port);
                if (Bonjour.Advertise(port) is var error and not 0) Log?.Invoke($"Bonjour-Anmeldung: Fehler {error}");
                while (true) _ = Serve(await listener.AcceptSocketAsync(awake));
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Log?.Invoke($"Anschluss {port}: {e.Message}, neuer Versuch");
                await Task.Delay(500, awake).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    async Task Serve(Socket socket)
    {
        Wire wire;
        try { wire = Wire.From(socket); }
        catch (Exception) { socket.Dispose(); return; }   // schon wieder weg
        await Handle(wire);
    }

    /// Bedient einen Rechner, der sich über diese Leitung meldet, bis sie endet. Die App ruft das für jede Bluetooth-Verbindung auf.
    public Task Serve(Wire wire) => Task.Run(() => Handle(wire));

    async Task Handle(Wire wire)
    {
        using var open = wire;
        var alive = awake?.Token ?? new(canceled: true);
        var scanned = code;
        Contact? computer;
        try
        {
            if (strangers.AddOrUpdate(wire.Address, 1, (_, n) => n + 1) > MaxStrangers) return;   // hält einen Störer davon ab, alle Plätze zu belegen
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(alive);
            patience.CancelAfter(TimeSpan.FromSeconds(wire.Route == Route.Wlan ? 5 : 15));
            computer = await Greeting.Answer(wire, Known, scanned, peer => Me(Busy(peer)), patience.Token);
        }
        catch (Exception) { return; }   // abgebrochen, Müll oder fremdes Programm
        finally { if (strangers.AddOrUpdate(wire.Address, 0, (_, n) => n - 1) == 0) strangers.TryRemove(new(wire.Address, 0)); }

        if (computer is null) return;
        if (Fits(computer.Hello) && !alive.IsCancellationRequested)
        {
            if (computer.Peer is not { } known) await Compare(computer, scanned!, alive);
            else if (!Busy(known))
            {
                used = true;
                _ = computer.Link.Send(new Ready());   // geht als Erstes hinaus, sobald die Verbindung läuft
                await Adopt(computer.Link, known with { Name = Clean(computer.Hello.Name) });
                return;
            }
        }
        await computer.Link.Decline();
    }

    /// Beim Wechsel des Weges beendet der Rechner die alte Verbindung, sobald er die neue übernommen hat. Bis dahin schickt sie noch los, was
    /// schon wartet. Was von dort noch kommt, ist überholt: Der Rechner schickt über die neue alles frisch.
    private protected override Task Retire(Link old, bool samePeer)
    {
        _ = samePeer ? old.Fade() : old.Finish();
        return Task.CompletedTask;
    }

    /// Ein Rechner muss warten, solange ein anderer dran ist, ein anderer gewünscht ist oder der bisherige gleich wiederkommen dürfte.
    bool Busy(Pairing? asking)
    {
        if (asking is null || asking.Id == Wanted) return false;
        var first = Current?.Peer.Id ?? Wanted ?? (Environment.TickCount64 < reserved ? Known.FirstOrDefault()?.Id : null);
        return first is { } id && id != asking.Id;
    }

    /// Hat sich der Rechner verabschiedet, darf gleich der nächste.
    private protected override void Ended(Route route, End end)
    {
        if (end != End.Farewell) reserved = Environment.TickCount64 + (long)AfterLoss.TotalMilliseconds;
        base.Ended(route, end);
    }

    private protected override void Want(Guid? id)
    {
        base.Want(id);
        wish?.Cancel();
        wish = Wanted is null ? null : new();
        if (wish is not null) _ = Forgo(wish.Token);
    }

    async Task Forgo(CancellationToken over)
    {
        await Task.Delay(Patience, over).ContinueWith(_ => { }, TaskScheduler.Default);
        lock (gate)
        {
            if (over.IsCancellationRequested) return;
            Want(null);
        }
        Notify();
    }

    /// Zeigt die Zahl und wartet, bis man sie am Rechner bestätigt hat.
    async Task Compare(Contact computer, PairingCode scanned, CancellationToken alive)
    {
        CancellationToken cancelled;
        lock (gate)
        {
            if (!ReferenceEquals(code, scanned)) return;   // ein Code gilt für einen Rechner
            (code, cancelled) = (null, scan!.Token);
            (Step, Asking) = (PairingStep.Comparing, new(Clean(computer.Hello.Name), Secrets.Number(computer.Secret)));
        }
        Notify();
        Message? answer = null;
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(alive, cancelled);
            patience.CancelAfter(CodeLife);
            await computer.Link.Say(new Ready());
            answer = await computer.Link.Hear(patience.Token);
        }
        catch (Exception e) { Log?.Invoke($"Kopplung: {e.Message}"); }
        if (answer is Paired) Remember(computer.Hello, computer.Secret);
        lock (gate)
        {
            Asking = null;
            if (!cancelled.IsCancellationRequested) Step = answer is Paired ? PairingStep.Done : PairingStep.Failed;
        }
        Notify();
    }
}

/// Macht iPhone und iPad im WLAN auffindbar. Über den Systemdienst, denn eigene Multicast-Pakete verlangen auf iOS eine Sondergenehmigung.
static class Bonjour
{
    static readonly Lock gate = new();
    static nint registration;

    public static int Advertise(int port)
    {
        if (!OperatingSystem.IsIOS() && !OperatingSystem.IsMacOS()) return 0;
        using var _ = gate.EnterScope();
        if (registration != 0) DNSServiceRefDeallocate(registration);
        registration = 0;
        var name = Guid.NewGuid().ToString("N")[..8];   // sonst nähme das System den Gerätenamen, und der verrät oft den Besitzer
        return DNSServiceRegister(out registration, 0, 0, name, "_folienheld2._tcp", null, null, BinaryPrimitives.ReverseEndianness((ushort)port), 0, 0, 0, 0);
    }

    [DllImport("/usr/lib/libSystem.dylib", CharSet = CharSet.Ansi)]
    static extern int DNSServiceRegister(out nint registration, uint flags, uint network, string? name, string type, string? domain, string? host,
                                         ushort bigEndianPort, ushort textLength, nint text, nint callback, nint context);
    [DllImport("/usr/lib/libSystem.dylib")]
    static extern void DNSServiceRefDeallocate(nint registration);
}
