using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Folienheld;

/// Was jedes System anders macht. Für iPhone und iPad steht es in Handy.iOS, für Android in Handy.Android, die Prüfungen bilden es nach.
public interface IHandset
{
    /// „iPhone“, „iPad“, „Handy“ oder „Tablet“, so heißt es hier und am Rechner. Nicht der Name des Geräts, denn der verrät meist den Besitzer.
    string Name { get; }
    /// Was man dem System erlauben soll, während es zum ersten Mal verbindet
    string Asks { get; }
    /// Woran es liegen könnte, wenn das lange nicht klappt
    string Missing { get; }
    /// Ordner nur für diese App
    string Folder { get; }
    /// Ordner für Folienbilder, den das System leeren darf
    string Cache { get; }
    /// Was sich der Kern merkt. Es enthält Geheimnisse, gehört also in den Schlüsselspeicher. Kommt von irgendeinem Thread und soll nicht auf die Oberfläche warten.
    byte[]? Pairings { get; set; }
    /// Macht das Handy über Bluetooth auffindbar. Kommt nur einmal; ab hier fragt das System nach der Erlaubnis.
    void StartRadio(Phone phone);
    /// Nur, wenn es sicher ausgeschaltet ist. Gibt es keins oder fehlt die Erlaubnis, hülfe Einschalten nicht. Die Oberfläche fragt jede Sekunde.
    bool BluetoothOff => false;
    /// Zeigt das Bild der Kamera und liest QR-Codes, bis `accept` einen annimmt oder man abbricht. Liefert, was für den Benutzer nicht geklappt hat.
    Task<string?> ScanCode(Func<string, bool> accept);
    void OpenSettings();
    /// Kurzes Vibrieren
    void Tap();
    /// Ob der Bildschirm an bleibt, auch wenn ihn lange niemand berührt
    bool Awake { set; }
}

/// `Classes`: die zuletzt gewählte Klasse je Präsentation, unter "" die letzte überhaupt
sealed record Habits(double NotesSize = 17, Dictionary<string, string>? Classes = null);

[JsonSerializable(typeof(Habits))]
sealed partial class HabitsJson : JsonSerializerContext;

/// Alles am Handy außer der Oberfläche: was der Rechner meldet, die Folienbilder und die Befehle. Der Rechner ist die einzige Quelle der Wahrheit,
/// das Handy zeigt also nie, was es geschickt hat, sondern was er zurückmeldet. Die Werte wechseln auf irgendeinem Thread: `State` nur einmal lesen
/// und damit weiterarbeiten, im nächsten Augenblick kann er weg sein.
public sealed class Remote
{
    /// Breite der Folienbilder. Über Bluetooth dauert eines selbst so noch 1 bis 3 s.
    const int Wide = 1280, Narrow = 640;
    /// So viele Folien voraus lädt es über Bluetooth. Alle auf einmal bremsten minutenlang den Laserpointer.
    const int Ahead = 5;

    /// Die Bilder einer Präsentation, so wie sie ankamen: Entpackt brauchte jedes rund 4 MB.
    sealed record Album(Deck Deck, ConcurrentDictionary<int, byte[]> Pictures);

    readonly IHandset handset;
    readonly Lock gate = new();
    readonly string habitsFile;
    Habits habits = new();
    volatile Album? album;
    int[] asked = [];   // worum es zuletzt gebeten hat und was noch aussteht, in dieser Reihenfolge
    int total;
    long asking;   // wann es darum bat oder zuletzt eines kam
    bool overview, awake, radio;
    (Guid Id, string Name) computer;
    Demo? demo;
    long lost;

    public Phone Phone { get; }
    /// Zuletzt gemeldeter Stand. Er bleibt, wenn die Verbindung abreißt. null: Bisher hat sich kein Rechner gemeldet.
    public State? State { get; private set; }
    public Classes Classes { get; private set; } = new([], []);
    public string Problem { get; private set; } = "";
    public long ShowSince { get; private set; } = Stopwatch.GetTimestamp();

    /// Etwas ist neu, das die Oberfläche zeigen könnte. Kommt auf irgendeinem Thread.
    public event Action? Changed;

    public Remote(IHandset handset, int port = Phone.Port)
    {
        this.handset = handset;
        habitsFile = Path.Combine(handset.Folder, "gewohnheiten.json");
        try { if (File.Exists(habitsFile)) habits = JsonSerializer.Deserialize(File.ReadAllBytes(habitsFile), HabitsJson.Default.Habits) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }   // dann eben die üblichen
        Phone = new(handset.Name, handset.Pairings, d => handset.Pairings = d, port);
        Phone.Changed += Watch;
        Phone.Joined += Join;
        Phone.Received += Receive;
    }

    /// Nimmt gerade jemand Befehle an?
    public bool Online => demo is not null || Phone.Peer is not null;
    public bool InDemo => demo is not null;
    /// So lange fehlt die Verbindung schon.
    public TimeSpan Lost => Online ? TimeSpan.Zero : Stopwatch.GetElapsedTime(lost);
    /// Der Rechner, von dem `State` stammt
    public Guid From => computer.Id;
    /// Sein Name, auch wenn die Verbindung gerade fehlt
    public string Computer => demo is not null ? "Beispiel" : computer.Name;
    /// Warum die Versionen nicht zusammenpassen, sonst null
    public string? TooOld => Phone.Outdated switch
    {
        Outdated.Here => "Diese App ist zu alt für die am Rechner. Bitte hier aktualisieren.",
        Outdated.There => "Die App am Rechner ist zu alt. Bitte dort aktualisieren.",
        _ => null
    };

    /// Die Präsentation zum Stand. null, solange der Rechner sie noch liest: Notizen und Bilder der vorigen wären falsch.
    Album? Shown => album is { } a && a.Deck.Id == State?.Deck ? a : null;
    public Deck? Deck => Shown?.Deck;
    public byte[]? Picture(int slide) => Shown?.Pictures.GetValueOrDefault(slide);
    /// Wie viele der zuletzt erbetenen Bilder schon da sind
    public (int Done, int Total) Loading { get { lock (gate) return (total - asked.Length, total); } }

    // Leben der App

    /// Beim Öffnen und bei jeder Rückkehr. Vor dem ersten Koppeln bleibt alles aus, sonst fragte das System zuerst nach WLAN und Bluetooth.
    public void Wake()
    {
        if (demo is null && (Phone.Known.Count > 0 || Phone.Step == PairingStep.Waiting)) Begin();
    }

    /// Erst wenn die App im Hintergrund ist. Abwarten, sonst erfährt es der Rechner nicht mehr.
    public Task Sleep()
    {
        awake = false;
        return Phone.Stop();
    }

    void Begin()
    {
        if (awake) return;   // Ein zweites Start() kappte die Verbindung, und iOS meldet die Rückkehr auch beim ersten Öffnen.
        awake = true;
        lost = Stopwatch.GetTimestamp();
        Phone.Start();
        if (radio) return;
        radio = true;
        handset.StartRadio(Phone);
    }

    /// Öffnet die Kamera zum Koppeln.
    public Task<string?> Pair() => handset.ScanCode(text =>
    {
        if (!Phone.Scan(text)) return Phone.Outdated == Outdated.Here;   // Code einer neueren Version: Kamera zu, die Oberfläche erklärt es.
        Begin();
        return true;
    });

    /// Doch nicht wechseln, sondern bei dem Rechner bleiben, den die App gerade zeigt.
    public void Stay() => Phone.Choose(computer.Id);

    /// Nach einem Abriss nicht mehr auf diesen Rechner warten.
    public void Leave()
    {
        State = null;
        Changed?.Invoke();
    }

    public async Task StartDemo()
    {
        await Sleep();   // sonst verbände sich ein bekannter Rechner mitten in der Demo
        demo = new();
        album = new(Demo.Deck, new(Enumerable.Range(1, Demo.Deck.Count).ToDictionary(n => n, Demo.Picture)));
        Problem = "";
        Play();
    }

    public void EndDemo()
    {
        (demo, album, State, Classes) = (null, null, null, new([], []));
        Wake();
        Changed?.Invoke();
    }

    void Play()
    {
        Take(demo!.State);
        Classes = demo.Classes;
        Changed?.Invoke();
    }

    // Befehle

    public void Send(Message command)
    {
        if (demo is null) { _ = Phone.Send(command); return; }
        if (command is Laser or LaserOff) return;
        demo.Handle(command);
        Play();
    }

    public void RestartClock()
    {
        ShowSince = Stopwatch.GetTimestamp();
        Changed?.Invoke();
    }

    /// Solange die Übersicht offen ist, lädt es auch über Bluetooth alle Bilder.
    public bool Overview { set { overview = value; Ask(); } }

    // Was sich das Handy von selbst merkt

    public double NotesSize { get => habits.NotesSize; set => Keep(habits with { NotesSize = Math.Clamp(value, 11, 41) }); }

    /// Klasse zu dieser Präsentation, sonst die zuletzt gewählte
    public SeatingPlan? Class
    {
        get
        {
            var chosen = habits.Classes?.GetValueOrDefault(State?.Title ?? "") ?? habits.Classes?.GetValueOrDefault("");
            return Classes.Plans.FirstOrDefault(p => p.Id == chosen) ?? Classes.Plans.FirstOrDefault();
        }
    }

    public void Choose(string plan) => Keep(habits with { Classes = new(habits.Classes ?? []) { [State?.Title ?? ""] = plan, [""] = plan } });

    void Keep(Habits now)
    {
        habits = now;
        if (demo is null)
            try { File.WriteAllBytes(habitsFile, JsonSerializer.SerializeToUtf8Bytes(now, HabitsJson.Default.Habits)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Phone.Log?.Invoke($"Gewohnheiten nicht gespeichert: {e.Message}"); }
        Changed?.Invoke();
    }

    // Was der Rechner meldet

    void Watch()
    {
        if (Phone.Peer is not null) lost = 0;
        else if (lost == 0) lost = Stopwatch.GetTimestamp();
        if (demo is null && Phone.Known.All(k => k.Id != computer.Id)) State = null;   // vergessen
        Changed?.Invoke();
    }

    void Join()
    {
        lock (gate) (asked, total) = ([], 0);   // Was unterwegs war, kommt nicht mehr.
        Problem = "";
        if (Phone.Peer is { } peer)
        {
            if (peer.Id != computer.Id) (State, album, Classes) = (null, null, new([], []));
            computer = (peer.Id, peer.Name);
        }
        Changed?.Invoke();
    }

    void Receive(Message m)
    {
        switch (m)
        {
            case State state: Take(state); break;
            case Deck deck: Take(deck); break;
            case SlideImage image: Take(image); break;
            case Classes classes: Classes = classes; break;
            case Problem problem: Problem = problem.Text; break;
            default: return;
        }
        Changed?.Invoke();
    }

    void Take(State now)
    {
        var before = State;
        State = now;
        if (now.Phase == Phase.Showing && before?.Phase != Phase.Showing) ShowSince = Stopwatch.GetTimestamp();
        if (now.Slide != before?.Slide || now.Deck != before.Deck) Ask();
    }

    void Take(Deck deck)
    {
        if (deck.Count < 1 || deck.Aspect is not (> 0.1 and < 10)) return;
        var same = album?.Deck.Id == deck.Id;
        if (!same) lock (gate) (asked, total) = ([], 0);
        album = new(deck, same ? album!.Pictures : Stored(deck));
        Ask();
    }

    void Take(SlideImage image)
    {
        if (album is not { } a || a.Deck.Id != image.Deck || image.Slide < 1 || image.Slide > a.Deck.Count) return;
        var jpeg = image.Jpeg.ToArray();
        a.Pictures[image.Slide] = jpeg;
        lock (gate) (asked, asking) = (asked[(Array.IndexOf(asked, image.Slide) + 1)..], Stopwatch.GetTimestamp());   // Was davor stand, ließ sich am Rechner nicht lesen.
        if (Drawer(a.Deck) is not { } folder) return;
        try
        {
            var file = Path.Combine(folder, $"{image.Slide}.jpg");
            File.WriteAllBytes(file + ".neu", jpeg);
            File.Move(file + ".neu", file, overwrite: true);   // sonst bliebe ein halbes Bild liegen, wenn die App genau jetzt endet
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // dann lädt es beim nächsten Mal wieder
    }

    /// Bittet um alles, was fehlt oder für den schnelleren Weg zu klein ist: erst die aktuelle Folie, dann die nächsten, zuletzt die davor.
    void Ask()
    {
        lock (gate)
        {
            if (demo is not null || State is not { } state || album is not { } a || a.Deck.Id != state.Deck || Phone.PeerRoute is not { } route) return;
            var (slow, count) = (route == Route.Bluetooth, a.Deck.Count);
            var width = slow ? Narrow : Wide;
            var current = Math.Clamp(state.Slide, 1, count);
            var order = Enumerable.Range(current, count - current + 1).Concat(Enumerable.Range(1, current - 1).Reverse());
            if (slow && !overview) order = order.Take(1 + Ahead);
            bool Missing(int slide) => !a.Pictures.TryGetValue(slide, out var jpeg) || JpegWidth(jpeg) is > 0 and var w && w < width * 0.9;

            // Das nächste schickt der Rechner schon. Noch einmal darum gebeten, käme es doppelt. Kommt lange nichts, war es dort nicht lesbar.
            var waiting = Stopwatch.GetElapsedTime(asking) < TimeSpan.FromSeconds(10);
            int[] underway = waiting && asked is [var first, ..] && Missing(first) ? [first] : [];
            int[] now = [.. underway, .. order.Where(Missing).Except(underway)];
            if (now.Length == underway.Length || waiting && now.SequenceEqual(asked)) return;
            (asked, total, asking) = (now, now.Length, Stopwatch.GetTimestamp());
            _ = Phone.Send(new NeedImages(a.Deck.Id, now[underway.Length..], width));
        }
    }

    /// Steht im Kopf der Datei. 0: kein JPEG
    static int JpegWidth(ReadOnlySpan<byte> jpeg)
    {
        for (var i = 2; i + 8 < jpeg.Length && jpeg[i] == 0xFF; i += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg[(i + 2)..]))
            if (jpeg[i + 1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return BinaryPrimitives.ReadUInt16BigEndian(jpeg[(i + 7)..]);
        return 0;
    }

    /// Ordner für die Bilder dieser Präsentation. Die Kennung kommt vom Rechner und darf nirgendwo anders hinführen.
    string? Drawer(Deck deck) => deck.Id.Length is > 0 and <= 64 && deck.Id.All(char.IsAsciiHexDigit) ? Path.Combine(handset.Cache, "Folien", deck.Id) : null;

    /// Bilder, die von früher noch da sind. Die aller anderen Präsentationen löscht es.
    ConcurrentDictionary<int, byte[]> Stored(Deck deck)
    {
        var found = new ConcurrentDictionary<int, byte[]>();
        if (Drawer(deck) is not { } folder) return found;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var other in Directory.GetDirectories(Path.GetDirectoryName(folder)!)) if (other != folder) Directory.Delete(other, true);
            foreach (var file in Directory.GetFiles(folder, "*.jpg"))
                if (int.TryParse(Path.GetFileNameWithoutExtension(file), out var slide) && slide >= 1 && slide <= deck.Count) found[slide] = File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Phone.Log?.Invoke($"Folienbilder: {e.Message}"); }
        return found;
    }
}
