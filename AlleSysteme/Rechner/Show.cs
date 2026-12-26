using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Folienheld;

/// Hält den Stand der Show, führt Befehle vom Handy aus und meldet ihm jede Änderung. Der Rechner ist die einzige Quelle der Wahrheit.
public sealed class Show
{
    /// Länger darf ein Befehl nicht liegen: Ein verspätetes „Weiter“ wäre schlimmer als keins.
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);
    /// So lange muss nach dem Speichern Ruhe sein, bevor das Handy neue Bilder bekommt. Auf OneDrive speichert PowerPoint alle paar Sekunden von selbst.
    static readonly TimeSpan Settled = TimeSpan.FromSeconds(2);

    /// Die Präsentation, die das Handy gerade kennt. `Deck` fehlt, solange die Notizen noch gelesen werden.
    sealed record Loaded(string Id, string File, string Saved, int Total, Slides Slides, double Aspect)
    {
        public Deck? Deck { get; set; }
    }

    readonly Computer computer;
    readonly IPowerPoint ppt;
    readonly Book book;
    readonly IDesktop desktop;
    readonly Func<Settings> settings;
    readonly Channel<(Message Command, long Since)> commands = Channel.CreateUnbounded<(Message, long)>();
    readonly Channel<NeedImages> pictures = Channel.CreateBounded<NeedImages>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });   // eine neue Bitte ersetzt die alte
    volatile Loaded? loaded;
    (string? Saved, long Since) saving;
    volatile bool newClasses;
    volatile string? blocked;   // siehe `Glance.Blocked`
    string? trouble;

    internal Show(Computer computer, IPowerPoint ppt, Book book, IDesktop desktop, Func<Settings> settings)
    {
        (this.computer, this.ppt, this.book, this.desktop, this.settings) = (computer, ppt, book, desktop, settings);
        computer.Received += Receive;
        computer.Joined += Greet;
        computer.Changed += () => { if (computer.Peer is null) desktop.LaserOff(); };
        book.Changed += () => newClasses = true;
    }

    public State State { get; private set; } = new(Phase.NoPowerPoint);
    /// Was zuletzt nicht ging, für den Benutzer. null, sobald wieder etwas klappt
    public string? Problem { get; private set; }
    public Action<string>? Log { get; init; }
    public event Action? Changed;

    public Task Run(CancellationToken ct) => Task.WhenAll(Task.Run(() => Work(ct), CancellationToken.None), Task.Run(() => SendPictures(ct), CancellationToken.None));

    /// Kommt auf dem Thread der Verbindung, soll also nicht warten.
    void Receive(Message m)
    {
        switch (m)
        {
            case Laser l when State.Phase == Phase.Showing && l.X is >= 0 and <= 1 && l.Y is >= 0 and <= 1:
                desktop.Laser(l.X, l.Y, loaded?.Aspect ?? 16.0 / 9, settings().LaserCode, settings().LaserSize);
                break;
            case Laser or LaserOff: desktop.LaserOff(); break;
            case Mark mark:
                book.Mark(mark);
                SendClasses();
                break;
            case NeedImages need: pictures.Writer.TryWrite(need); break;
            default: commands.Writer.TryWrite((m, Stopwatch.GetTimestamp())); break;
        }
    }

    void Greet()
    {
        _ = computer.Send(State);
        if (loaded?.Deck is { } deck) _ = computer.Send(deck);
        SendClasses();
        if (blocked is { } reason) _ = computer.Send(new Problem(reason));   // sonst stünde am Handy nur, dass nichts offen ist
    }

    void SendClasses()
    {
        newClasses = false;
        _ = computer.Send(book.Classes);
    }

    async Task Work(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // Auch ohne Befehl laufend nachsehen, denn man blättert ja auch direkt am Rechner.
            using var rest = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rest.CancelAfter(computer.Peer is null ? 1000 : 300);
            Message? command = null;
            try
            {
                (command, var since) = await commands.Reader.ReadAsync(rest.Token);
                if (Stopwatch.GetElapsedTime(since) < Patience) await Perform(command);
            }
            catch (OperationCanceledException) { }
            try
            {
                await Look(tell: command is not null);
                trouble = null;
            }
            catch (Exception e)   // beschäftigt oder gerade beim Schließen: Der letzte Stand gilt weiter
            {
                if (trouble != e.Message) Log?.Invoke($"PowerPoint: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");
                trouble = e.Message;
            }
            if (newClasses) SendClasses();
        }
        desktop.LaserOff();
    }

    async Task Perform(Message command)
    {
        try
        {
            if (command is GoTo to)
            {
                if (loaded?.Slides.Position(to.Slide) is not { } position) return;
                command = new GoTo(position);
            }
            await ppt.Perform(command, Patience);
            if (command is StartShow) desktop.ShowToFront();
            Tell(null);
        }
        catch (Exception e) { Tell(e is InvalidOperationException or TimeoutException ? e.Message : $"PowerPoint hat das abgelehnt: {e.Message}"); }
    }

    void Tell(string? problem)
    {
        if (problem is not null || Problem is not null) _ = computer.Send(new Problem(problem ?? ""));
        if (problem == Problem) return;
        Problem = problem;
        Changed?.Invoke();
    }

    /// Liest den Stand aus PowerPoint und meldet ihn, wenn er neu ist, nach einem Befehl immer.
    async Task Look(bool tell)
    {
        var now = await ppt.Look();
        var was = blocked;
        blocked = now.Blocked;
        if (blocked is not null) { if (Problem != blocked) Tell(blocked); }
        else if (Problem == was || now.Phase != State.Phase) Tell(null);   // Was vorhin nicht ging, sagt jetzt nichts mehr.
        if (now.Phase is Phase.Editing or Phase.Showing) await Load(now);
        else loaded = null;

        var slides = loaded?.Slides ?? new([]);
        var open = now.Open is { } names && State.Open is { } before && names.SequenceEqual(before) ? before : now.Open;   // dasselbe Feld, sonst gälte jeder Stand als neu
        var showing = now.Phase == Phase.Showing;
        var state = new State(now.Phase, now.Title, loaded?.Id, showing ? slides.Visible(now.Position) : 0, slides.Count, now.Step, now.Steps, now.Black, loaded is { Deck: null }, open);
        if (!showing) desktop.LaserOff();
        if (state == State && !tell) return;
        var changed = state != State;
        State = state;
        _ = computer.Send(state);
        if (changed) Changed?.Invoke();
    }

    /// Liest Folien und Notizen neu, wenn eine andere Präsentation dran ist, sie gespeichert wurde oder die Show beginnt. Dann zählt jede
    /// Änderung sofort: Viele speichern noch schnell und starten, oder starten, ohne zu speichern.
    async Task Load(Glance now)
    {
        var other = loaded is null || loaded.File != now.File || loaded.Total != now.Total;
        if (!other)
        {
            if (now.Saved != saving.Saved) saving = (now.Saved, Stopwatch.GetTimestamp());
            var saved = now.Saved is not null && now.Saved != loaded!.Saved && Stopwatch.GetElapsedTime(saving.Since) > Settled;
            var starting = now.Phase == Phase.Showing && State.Phase != Phase.Showing;
            if (!saved && !starting) return;
        }
        var (slides, aspect, time, changed) = await ppt.Read(now.File);
        // Welche Folien ausgeblendet sind, gehört zur Kennung, denn damit verschieben sich die Nummern der Bilder am Handy. Ist etwas nicht gespeichert,
        // hilft nur eine neue: Was sich geändert hat, verrät PowerPoint nicht.
        var content = $"{now.File}|{(changed || time == "" ? Guid.NewGuid().ToString() : time)}|{string.Concat(slides.Hidden.Select(h => h ? '-' : '+'))}|{aspect}";
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..16];
        if (id == loaded?.Id) return;
        var next = loaded = new(id, now.File, time, now.Total, slides, aspect);
        _ = Task.Run(() => LoadNotes(next));   // Befehle kommen zwischen zwei Folien dran
    }

    async Task LoadNotes(Loaded deck)
    {
        var notes = new List<string>();
        for (var position = 1; position <= deck.Total && loaded == deck; position++)
        {
            if (deck.Slides.Hidden[position - 1]) continue;
            try { notes.Add(await Patiently(deck, () => ppt.Notes(deck.File, position))); }
            catch (Exception e)
            {
                Log?.Invoke($"Notizen zu Folie {position}: {e.Message}");
                notes.Add("");
            }
        }
        if (loaded != deck) return;
        deck.Deck = new(deck.Id, deck.Slides.Count, deck.Aspect, [.. notes]);
        _ = computer.Send(deck.Deck);
        Log?.Invoke($"Präsentation gelesen, Folien: {deck.Deck.Count}");
        try { await ppt.Prepare(deck.File); }
        catch (Exception e) { Log?.Invoke($"Folienbilder: {e.Message}"); }   // Dann versucht es das erste Bild noch einmal.
    }

    /// Wartet auch einen langen Dialog ab, solange die Präsentation dran ist. Notizen und Bilder fehlten sonst die ganze Stunde.
    async Task<T> Patiently<T>(Loaded deck, Func<Task<T>> read)
    {
        while (true)
        {
            try { return await read(); }
            catch (TimeoutException) when (loaded == deck) { }
        }
    }

    async Task SendPictures(CancellationToken ct)
    {
        try
        {
            await foreach (var need in pictures.Reader.ReadAllAsync(ct))
                foreach (var slide in need.Slides)
                {
                    if (pictures.Reader.Count > 0 || loaded is not { } deck || deck.Id != need.Deck) break;
                    if (deck.Slides.Position(slide) is not { } position) continue;
                    try
                    {
                        var jpeg = await Patiently(deck, () => ppt.Picture(deck.File, position, Math.Clamp(need.Width, 160, 1920), deck.Aspect));
                        if (!await computer.Send(new SlideImage(deck.Id, slide) { Jpeg = jpeg })) break;   // Verbindung weg: Das Handy bittet nach dem Verbinden neu
                    }
                    catch (Exception e) { Log?.Invoke($"Bild von Folie {slide}: {e.Message}"); }
                }
        }
        catch (OperationCanceledException) { }
    }
}
