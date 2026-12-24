using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace Probe;

public enum Kind : byte { Hello = 1, Ping, Pong, Image, ImageShown, Slide, Laser, LaserEcho, LaserUp, Command, Report }

/// Eine Verbindung zwischen Rechner und Handy. Jede Nachricht: 4 Byte Länge des Inhalts (big endian), 1 Byte Art, Inhalt.
/// Unverschlüsselt und ohne Kopplung: nur für erzeugte Testfolien, nie für Klassendaten.
public sealed class Connection : IDisposable
{
    public const byte Version = 1;
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(4);
    const int MaxBody = 4 * 1024 * 1024, MaxHello = 256;
    /// Lebenszeichen halten den WLAN-Adapter wach. Ein Windows-Laptop bekommt sonst bis zu 0,6 s zu spät mit, was das Handy schickt.
    /// Gemessen ist die Verspätung höchstens so lang wie dieser Abstand, deshalb kürzer, solange der Laserpointer an ist.
    static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(100), LaserBeat = TimeSpan.FromMilliseconds(30);

    readonly Stream input, output;
    readonly TimeSpan? rhythm;
    readonly Channel<byte[]> outbox = Channel.CreateUnbounded<byte[]>();
    readonly CancellationTokenSource stop = new();
    readonly PeriodicTimer beat;
    string? reason;
    long heard;

    public string Peer { get; private set; } = "";
    /// Laufzeit hin und zurück in ms, aus dem Lebenszeichen.
    public double RoundTrip { get; private set; } = double.NaN;
    /// Kommt auf einem Hintergrund-Thread an.
    public event Action<Kind, byte[]>? Received;

    public Connection(Socket socket) : this(new NetworkStream(socket, ownsSocket: true)) => socket.NoDelay = true;   // Laserpunkte sofort senden statt sammeln

    /// Für Wege neben dem WLAN. `rhythm` ersetzt den Takt der Lebenszeichen, der nur für WLAN-Adapter so schnell sein muss.
    public Connection(Stream input, Stream? output = null, TimeSpan? rhythm = null)
    {
        (this.input, this.output, this.rhythm) = (input, output ?? input, rhythm);
        beat = new(rhythm ?? Beat);
    }

    /// Rechner: meldet sich an. `session: false` prüft nur, ob das Handy erreichbar ist, und stört keine laufende Verbindung.
    public async Task Greet(string name, bool session, CancellationToken ct)
    {
        await output.WriteAsync(Hello(name, session), ct);
        await ReadHello(ct);
    }

    /// Handy: beantwortet die Anmeldung. Liefert, ob der Rechner eine dauerhafte Verbindung will.
    public async Task<bool> Answer(string name, CancellationToken ct)
    {
        var session = await ReadHello(ct);
        await output.WriteAsync(Hello(name, true), ct);
        return session;
    }

    static byte[] Hello(string name, bool session) => Frame(Kind.Hello, [Version, session ? (byte)1 : (byte)0, .. Encoding.UTF8.GetBytes(name)]);

    async Task<bool> ReadHello(CancellationToken ct)
    {
        var (kind, body) = await Read(MaxHello, ct);
        if (kind != Kind.Hello || body.Length < 2 || body[0] != Version) throw new InvalidDataException("keine Folienheld-Probe oder andere Version");
        Peer = Encoding.UTF8.GetString(body, 2, body.Length - 2);
        return body[1] == 1;
    }

    public void Send(Kind kind, params ReadOnlySpan<byte> body) => outbox.Writer.TryWrite(Frame(kind, body));

    public void Close(string why)
    {
        Interlocked.CompareExchange(ref reason, why, null);
        stop.Cancel();
    }

    /// Läuft, bis eine Seite trennt oder 4 s lang nichts ankommt. Liefert den Grund.
    public async Task<string> Run()
    {
        heard = Stopwatch.GetTimestamp();
        Task[] loops = [ReadLoop(), WriteLoop(), BeatLoop()];
        var first = await Task.WhenAny(loops);
        Close(first.Exception?.GetBaseException() switch
        {
            null or EndOfStreamException => "Gegenseite hat getrennt",
            IOException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionReset } } => "zurückgesetzt, vom Netz oder der Gegenseite",
            var e => e.Message
        });
        Dispose();
        await Task.WhenAll(loops).ContinueWith(t => t.Exception);   // zur Kenntnis genommen: Die übrigen Schleifen scheitern nur als Folge des Trennens
        return reason!;
    }

    async Task ReadLoop()
    {
        while (true)
        {
            var (kind, body) = await Read(MaxBody, stop.Token);
            heard = Stopwatch.GetTimestamp();
            if (kind == 0) throw new EndOfStreamException();   // über Bluetooth der Abschied, siehe Packets
            var period = rhythm ?? kind switch { Kind.Laser => LaserBeat, Kind.LaserUp => Beat, _ => beat.Period };
            if (beat.Period != period) beat.Period = period;   // nur bei Änderung, denn Setzen beginnt den Takt von vorn
            if (kind == Kind.Ping) Send(Kind.Pong, body);
            else if (kind == Kind.Pong && body.Length == 8) RoundTrip = Since(body);
            else Received?.Invoke(kind, body);
        }
    }

    async Task WriteLoop()
    {
        await foreach (var frame in outbox.Reader.ReadAllAsync(stop.Token)) await output.WriteAsync(frame, stop.Token);
    }

    async Task BeatLoop()
    {
        do
        {
            if (Stopwatch.GetElapsedTime(heard) > Silence) { Close("4 s nichts gehört"); return; }
            Send(Kind.Ping, Now());
        } while (await beat.WaitForNextTickAsync(stop.Token));
    }

    async Task<(Kind, byte[])> Read(int max, CancellationToken ct)
    {
        var head = new byte[5];
        await input.ReadExactlyAsync(head, ct);
        var length = BinaryPrimitives.ReadInt32BigEndian(head);
        if (length < 0 || length > max) throw new InvalidDataException($"ungültige Länge {length}");
        var body = new byte[length];
        for (var got = 0; got < length; heard = Stopwatch.GetTimestamp())   // auch ein halbes Bild ist ein Lebenszeichen: Über Bluetooth kann eins länger als `Silence` dauern
        {
            var n = await input.ReadAsync(body.AsMemory(got), ct);
            if (n == 0) throw new EndOfStreamException();
            got += n;
        }
        return ((Kind)head[4], body);
    }

    static byte[] Frame(Kind kind, ReadOnlySpan<byte> body)
    {
        var frame = new byte[5 + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
        frame[4] = (byte)kind;
        body.CopyTo(frame.AsSpan(5));
        return frame;
    }

    /// Zeitstempel zum Zurückschicken: Nur wer ihn erzeugt hat, wertet ihn aus. Die Uhren müssen also nicht gleich gehen.
    public static byte[] Now() => BitConverter.GetBytes(Stopwatch.GetTimestamp());
    public static double Since(ReadOnlySpan<byte> stamp) => Stopwatch.GetElapsedTime(BitConverter.ToInt64(stamp)).TotalMilliseconds;

    public void Dispose()
    {
        output.Dispose();
        input.Dispose();
        beat.Dispose();
    }
}
