using System.Buffers.Binary;
using System.Diagnostics;

namespace Folienheld;

/// Wie eine Verbindung endete: mit Abschied, weil 4 s lang nichts kam, oder abgerissen
enum End { Farewell, Silence, Broken }

/// Verschlüsselte Verbindung. Auf der Leitung: 2 Byte Länge (big endian), dann verschlüsselt 1 Byte Art und der Inhalt.
/// Eiliges überholt Großes (Bilder, Notizen, Klassen), das in Stücken geht. Vom Laserpointer zählt nur der neueste Punkt.
/// Jedes Stück wird bestätigt (`Got`, Inhalt: wie viele), und nur wenige sind zugleich unterwegs. Sonst hortet das System, was wir ihm geben,
/// macOS über Bluetooth 8 KB, und Eiliges steht dahinter 0,4 s lang an.
sealed class Link(Wire wire, Cipher send, Cipher receive, bool computer)
{
    enum Kind : byte { Farewell, Beat, Whole, Piece, Last, Got }

    internal static readonly TimeSpan Silence = TimeSpan.FromSeconds(4);
    static readonly TimeSpan LaserPatience = TimeSpan.FromSeconds(1), Grace = TimeSpan.FromSeconds(0.5);
    const int MaxMessage = 16 * 1024 * 1024, Window = 3;

    readonly Lock gate = new();
    readonly Queue<byte[]> urgent = new();
    readonly Queue<(byte[] Content, TaskCompletionSource<bool> Done)> big = new();
    byte[]? laser;
    int sent;   // so viel ist vom ersten großen Inhalt schon unterwegs
    int flying, owed;   // Stücke, die noch niemand bestätigt hat, und solche, die wir noch bestätigen müssen
    bool finishing;
    readonly SemaphoreSlim work = new(0);
    readonly CancellationTokenSource stop = new();
    readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool laserOn;

    /// Lebenszeichen, wenn sonst nichts zu senden ist. Im WLAN hält der Rechner damit seinen Adapter wach: Ein Windows-Laptop bekommt sonst
    /// bis zu 0,6 s zu spät mit, was das Handy schickt. Gemessen ist die Verspätung höchstens so lang wie dieser Abstand.
    TimeSpan Beat => TimeSpan.FromMilliseconds(!computer || wire.Route != Route.Wlan ? 1000 : laserOn ? 30 : 100);

    public Wire Wire => wire;
    /// Warum die Verbindung abriss, für das Protokoll
    public string? Why { get; private set; }
    /// Kommt auf einem Hintergrund-Thread an, eine Nachricht nach der anderen.
    public event Action<Message>? Received;

    /// Vor `Run`, beim Verbinden: eine Nachricht sagen oder hören
    public Task Say(Message m) => WriteFrame(Kind.Whole, m.Encode());
    public async Task<Message?> Hear(CancellationToken ct) => await ReadFrame(ct) is (Kind.Whole, var content) ? Message.Decode(content) : null;

    /// true, sobald die Nachricht unterwegs ist (Großes: ganz). false: Die Verbindung ist zu Ende.
    public Task<bool> Send(Message m)
    {
        var content = m.Encode();
        var result = Task.FromResult(true);
        lock (gate)
        {
            if (finishing) return Task.FromResult(false);
            switch (m)
            {
                case Laser or LaserOff: laser = content; break;
                case Deck or SlideImage or Classes:
                    var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    big.Enqueue((content, done));
                    result = done.Task;
                    break;
                default:
                    if (content.Length > 60_000) throw new ArgumentException($"{m.GetType().Name} ist mit {content.Length} Byte zu groß");
                    urgent.Enqueue(content);
                    break;
            }
        }
        work.Release();
        return result;
    }

    /// Schickt Eiliges noch los und verabschiedet sich. Fertig, wenn auch die Gegenseite so weit ist, spätestens nach 0,5 s.
    /// Wer die Leitung sofort schlösse, risse unter Windows mit, was dort noch ungelesen ist.
    public async Task Finish()
    {
        lock (gate) finishing = true;
        work.Release();
        await Task.WhenAny(ended.Task, Task.Delay(Grace));
        Close();
    }

    /// Abschied von einem Rechner, mit dem `Run` nie begann. Bluetooth kennt kein „aufgelegt“, und ein iPhone kann nicht von sich aus trennen.
    public async Task Decline()
    {
        try { await WriteFrame(Kind.Farewell, default); }
        catch (Exception) { }   // er ist schon weg
    }

    /// Überlässt den Abschied der Gegenseite und hört schon weg.
    public async Task Fade()
    {
        Received = null;
        await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        Close();
    }

    public void Close()
    {
        stop.Cancel();
        wire.Dispose();
    }

    /// Läuft, bis eine Seite sich verabschiedet, die Leitung reißt oder 4 s lang nichts kommt. Gelesen wird erst, wenn `before` fertig ist.
    public async Task<End> Run(Task before)
    {
        Task<End> reading = Read(before);
        Task writing = Write();
        var end = End.Broken;
        try
        {
            if (await Task.WhenAny(reading, writing) == writing) await writing;   // Fehler oder unser Abschied; danach noch lesen, was von drüben kommt
            end = await reading;
            if (end == End.Farewell)
            {
                lock (gate) finishing = true;
                work.Release();
                await writing.WaitAsync(Grace);
            }
        }
        catch (Exception e) { Why = e.Message; }
        Close();
        await Task.WhenAll(reading, writing).ContinueWith(t => t.Exception, TaskScheduler.Default);   // was jetzt noch scheitert, folgt nur aus dem Schließen
        lock (gate)
        {
            finishing = true;
            foreach (var (_, done) in big) done.TrySetResult(false);
            big.Clear();
        }
        if (laserOn) Received?.Invoke(new LaserOff());
        ended.TrySetResult();
        return end;
    }

    async Task Write()
    {
        while (true)
        {
            var (kind, content, done) = NextFrame();
            if (kind == Kind.Beat && await work.WaitAsync(Beat, stop.Token)) continue;
            var written = false;
            try
            {
                await WriteFrame(kind, content);
                written = true;
            }
            finally { done?.TrySetResult(written); }
            if (kind == Kind.Farewell) return;
        }
    }

    /// Was jetzt dran ist. Verschlüsselt wird erst danach, denn die Nummern müssen in der Reihenfolge des Sendens laufen.
    (Kind, ReadOnlyMemory<byte>, TaskCompletionSource<bool>?) NextFrame()
    {
        lock (gate)
        {
            if (owed > 0)
            {
                byte[] count = [(byte)owed];
                owed = 0;
                return (Kind.Got, count, null);
            }
            if (urgent.TryDequeue(out var content)) return (Kind.Whole, content, null);
            if (laser is { } point)
            {
                laser = null;
                return (Kind.Whole, point, null);
            }
            if (finishing) return (Kind.Farewell, default, null);
            if (flying >= Window || !big.TryPeek(out var first)) return (Kind.Beat, default, null);
            flying++;
            var piece = first.Content.AsMemory(sent, Math.Min(wire.Piece, first.Content.Length - sent));
            sent += piece.Length;
            if (sent < first.Content.Length) return (Kind.Piece, piece, null);
            sent = 0;
            big.Dequeue();
            return (Kind.Last, piece, first.Done);
        }
    }

    async Task<End> Read(Task before)
    {
        await before;
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var parts = new MemoryStream();
        long laserAt = 0;
        void Deliver(byte[] content)
        {
            if (Message.Decode(content) is not { } m) return;
            if (m is Laser or LaserOff) (laserOn, laserAt) = (m is Laser, Stopwatch.GetTimestamp());
            Received?.Invoke(m);
        }
        while (true)
        {
            patience.CancelAfter(Silence);
            var reading = ReadFrame(patience.Token);
            if (laserOn)
            {
                var left = LaserPatience - Stopwatch.GetElapsedTime(laserAt);
                if (left <= TimeSpan.Zero || await Task.WhenAny(reading, Task.Delay(left)) != reading)
                {
                    laserOn = false;
                    Received?.Invoke(new LaserOff());
                }
            }
            Kind kind; byte[] content;
            try { (kind, content) = await reading; }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { return End.Silence; }
            switch (kind)
            {
                case Kind.Farewell: return End.Farewell;
                case Kind.Whole: Deliver(content); break;
                case Kind.Got:
                    lock (gate) flying -= content[0];
                    work.Release();
                    break;
                case Kind.Piece or Kind.Last:
                    lock (gate) owed++;
                    work.Release();
                    if (parts.Length + content.Length > MaxMessage) throw new InvalidDataException("Nachricht zu groß");
                    parts.Write(content);
                    if (kind == Kind.Piece) break;
                    Deliver(parts.ToArray());
                    parts.SetLength(0);
                    break;
            }
        }
    }

    async Task WriteFrame(Kind kind, ReadOnlyMemory<byte> content)
    {
        var locked = send.Seal([(byte)kind, .. content.Span]);
        await wire.Output.WriteAsync((byte[])[(byte)(locked.Length >> 8), (byte)locked.Length, .. locked], stop.Token);
    }

    async Task<(Kind, byte[])> ReadFrame(CancellationToken ct)
    {
        var size = new byte[2];
        await wire.Input.ReadExactlyAsync(size, ct);
        var locked = new byte[BinaryPrimitives.ReadUInt16BigEndian(size)];
        await wire.Input.ReadExactlyAsync(locked, ct);
        var plain = receive.Open(locked);
        return plain.Length > 0 ? ((Kind)plain[0], plain[1..]) : throw new InvalidDataException("leeres Paket");
    }
}
