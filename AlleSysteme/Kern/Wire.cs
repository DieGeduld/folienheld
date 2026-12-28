using System.Diagnostics;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;

namespace Folienheld;

public enum Route { Wlan, Bluetooth }

/// Eine offene Leitung zum anderen Gerät, noch ohne Verschlüsselung.
public sealed record Wire(Stream Input, Stream Output, Route Route, string Address) : IDisposable
{
    internal const int BluetoothPiece = 1_000;
    /// So groß ist ein Stück einer großen Nachricht. Über Bluetooth (30–55 KB/s) dauert eins rund 25 ms, länger wartet Eiliges kaum.
    internal int Piece => Route == Route.Bluetooth ? BluetoothPiece : 16_000;

    internal static Wire From(Socket socket)
    {
        socket.NoDelay = true;               // Laserpunkte sofort senden statt sammeln
        socket.SendBufferSize = 64 * 1024;   // mehr Vorrat hielte im langsamen WLAN Eiliges auf
        var stream = new NetworkStream(socket, ownsSocket: true);
        return new(stream, stream, Route.Wlan, ((IPEndPoint)socket.RemoteEndPoint!).Address.ToString());
    }

    public void Dispose()
    {
        Output.Dispose();
        Input.Dispose();
    }
}

/// Macht aus einzelnen Funkpaketen eine Leitung. Bluetooth LE überträgt nur kleine Stücke und nimmt nicht jederzeit das nächste an.
public sealed class Packets
{
    /// Kennungen für Bluetooth, auf allen Systemen gleich: der Dienst, den das Handy anbietet, das Merkmal, über das es sendet (der Rechner
    /// bestellt es), und das, in das der Rechner schreibt (ohne Antwort).
    public const string Service = "AB759FB1-C844-40C3-813E-8D784E02478E", FromPhone = "AB759FB2-C844-40C3-813E-8D784E02478E", ToPhone = "AB759FB3-C844-40C3-813E-8D784E02478E";

    /// Mehr darf ein Paket nach der Norm nicht enthalten, auch wenn die Verbindung mehr fasst. Android verwirft längere.
    const int Largest = 512;

    readonly Pipe incoming = new(new PipeOptions(pauseWriterThreshold: 0));
    readonly Pipe outgoing = new(new PipeOptions(pauseWriterThreshold: Wire.BluetoothPiece, resumeWriterThreshold: Wire.BluetoothPiece / 2));
    readonly SemaphoreSlim ready = new(0);
    volatile bool closed;

    public Wire Open(string address) => new(incoming.Reader.AsStream(), outgoing.Writer.AsStream(), Route.Bluetooth, address);

    /// Ein Paket ist angekommen. Immer nacheinander aufrufen.
    public void Feed(byte[] packet) { lock (ready) if (!closed) _ = incoming.Writer.WriteAsync(packet); }

    /// Der Funk nimmt wieder Pakete an.
    public void Ready() => ready.Release();

    /// Die Gegenseite ist weg.
    public void Close()
    {
        lock (ready)
        {
            closed = true;
            incoming.Writer.Complete();
        }
        ready.Release();
    }

    /// Schickt alles los, so viel wie möglich je Paket. `send` liefert false, solange der Funk nichts annimmt; nach 4 s gilt er als tot.
    /// Endet, wenn unsere Seite fertig ist: Dann den Funk trennen.
    public Task Pump(Func<int> limit, Func<byte[], bool> send) => Task.Run(async () =>
    {
        while (await outgoing.Reader.ReadAsync() is var read && !(read.IsCompleted && read.Buffer.IsEmpty))
        {
            var piece = read.Buffer.Slice(0, Math.Min(read.Buffer.Length, Math.Min(limit(), Largest)));
            var packet = System.Buffers.BuffersExtensions.ToArray(piece);
            var since = Stopwatch.GetTimestamp();
            while (!closed && !send(packet))
            {
                if (Stopwatch.GetElapsedTime(since) > Link.Silence) Close();
                await ready.WaitAsync(100);
            }
            outgoing.Reader.AdvanceTo(piece.End);
        }
    });
}
