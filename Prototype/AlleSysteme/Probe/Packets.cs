using System.Buffers;
using System.IO.Pipelines;

namespace Probe;

/// Macht aus einzelnen Funkpaketen zwei Datenströme für Connection. Bluetooth LE überträgt nur kleine Stücke und nimmt nicht
/// jederzeit das nächste an.
public sealed class Packets
{
    readonly Pipe incoming = new(new PipeOptions(pauseWriterThreshold: 0)), outgoing = new();
    readonly SemaphoreSlim ready = new(0);
    volatile bool closed;

    public Stream Input => incoming.Reader.AsStream();
    public Stream Output => outgoing.Writer.AsStream();

    /// Ein Paket ist angekommen. Immer vom selben Thread aufrufen.
    public void Feed(byte[] packet) { if (!closed) _ = incoming.Writer.WriteAsync(packet); }

    /// Der Funk nimmt wieder Pakete an.
    public void Ready() => ready.Release();

    /// Die Gegenseite ist weg.
    public void Close()
    {
        closed = true;
        incoming.Writer.Complete();
        ready.Release();
    }

    /// Schickt alles aus Output los, so viel wie möglich je Paket. `send` liefert false, solange der Funk nichts annimmt.
    public async Task Pump(Func<int> limit, Func<byte[], bool> send)
    {
        async Task Out(byte[] bytes) { while (!closed && !send(bytes)) await ready.WaitAsync(); }
        while (await outgoing.Reader.ReadAsync() is var read && !(read.IsCompleted && read.Buffer.IsEmpty))
        {
            var piece = read.Buffer.Slice(0, Math.Min(read.Buffer.Length, limit()));
            await Out(piece.ToArray());
            outgoing.Reader.AdvanceTo(piece.End);
        }
        await Out(new byte[5]);   // leere Nachricht der Art 0: Bluetooth kennt kein „aufgelegt“, die Gegenseite merkte es sonst erst nach 4 s
    }
}
