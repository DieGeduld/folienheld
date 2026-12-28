using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Folienheld.Pruefung;

/// Prüft den Kern ohne Geräte. Dieselben Prüfungen laufen auf dem Mac und im iPhone-Simulator.
static partial class Checks
{
    static Action<string> print = _ => { };
    static int failed;

    /// Liefert die Zahl der Fehler. `only`: nur diese Teile, sonst alle. Sie teilen nichts miteinander und laufen gleichzeitig.
    public static async Task<int> Run(Action<string> output, string[] only)
    {
        print = output;
        Task Try(Func<Task> part) => only.Length > 0 && !only.Contains(part.Method.Name) ? Task.CompletedTask : Task.Run(async () =>
        {
            try { await part(); }
            catch (Exception e) { Check(part.Method.Name, false, e.ToString()); }
        });
        Func<Task>[] parts = [Noise, Messages, Links, Strangers, PairingFlow, LateScan, Attacks, Reconnect, Silence, Routes, RadioOnly, OtherPhone, BadWlan, TwoComputers, StuckRadio, TwoByRadio, Hop, Versions, SurfaceThread, Hotspot];
        foreach (var name in only.Except([.. parts.Select(p => p.Method.Name), nameof(Lanes), nameof(RealBonjour)])) Check(name, false, "diesen Teil gibt es nicht");   // sonst hieße es „in Ordnung“, ohne dass etwas lief
        await Task.WhenAll(parts.Select(Try));
        await Try(Lanes);   // allein, denn hier zählen einzelne Millisekunden
        // Allein, denn die Anmeldung bei Bonjour gibt es je App nur einmal, und die Handys der anderen Teile überschreiben sie.
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()) await Try(RealBonjour);
        print(failed == 0 ? "Alles in Ordnung." : $"{failed} Prüfungen fehlgeschlagen.");
        return failed;
    }

    static void Check(string what, bool ok, string detail = "")
    {
        lock (print) print($"{(ok ? "✓" : "✗")} {what}{(detail == "" ? "" : $" ({detail})")}");
        if (!ok) Interlocked.Increment(ref failed);
    }

    /// Wartet, bis etwas eintritt, und liefert die Millisekunden. NaN: nicht rechtzeitig.
    static async Task<double> Until(Func<bool> done, double seconds)
    {
        var since = Stopwatch.GetTimestamp();
        while (!done() && Stopwatch.GetElapsedTime(since).TotalSeconds < seconds) await Task.Delay(3);
        return done() ? Stopwatch.GetElapsedTime(since).TotalMilliseconds : double.NaN;
    }

    static byte[] Bytes(string hex) => Convert.FromHexString(hex);
    static byte[] Random(int size) => RandomNumberGenerator.GetBytes(size);
    static bool Fails(Action action)
    {
        try { action(); return false; }
        catch (Exception) { return true; }
    }

    /// Ein Gerät samt dem, was es sich merkt. Ein zweites mit demselben `Saved` ist dasselbe Gerät nach einem Neustart.
    sealed class Saved { public byte[]? Data; }

    static byte[] Save(Guid me, params Pairing[] others) => JsonSerializer.SerializeToUtf8Bytes(new Memory(me, others), Json.Default.Memory);

    /// Handy und Rechner, die sich schon kennen
    static (Saved Phone, Saved Computer) Friends()
    {
        var (phone, computer, secret) = (Guid.NewGuid(), Guid.NewGuid(), Random(32));
        return (new() { Data = Save(phone, new Pairing(computer, "Rechner", secret)) }, new() { Data = Save(computer, new Pairing(phone, "Handy", secret)) });
    }

    static Phone NewPhone(Saved saved, int port, string name = "Handy") => new(name, saved.Data, d => saved.Data = d, port);

    /// Ein laufender Rechner, der das Handy unter 127.0.0.1 sucht
    static Computer NewComputer(Saved saved, int port, CancellationToken ct, string name = "Rechner", Radio? radio = null)
    {
        var c = new Computer(name, saved.Data, d => saved.Data = d, port) { Typed = IPAddress.Loopback, Bluetooth = radio is null ? null : radio.Scan };
        _ = c.Run(ct);
        return c;
    }

    static bool Together(Phone p, Computer c) => p.Peer is not null && c.Peer is not null;

    /// Sitzt im WLAN zwischen Rechner (`port`) und Handy (`Target`). Lässt sich umlenken, abschalten und zum Funkloch machen.
    sealed class Relay : IDisposable
    {
        readonly TcpListener listener;
        readonly IPAddress address;
        volatile int target;
        public volatile bool Hole;   // alles verschwindet, die Leitungen bleiben offen

        /// `phone`: Adresse des Handys, sonst dieses Gerät
        public Relay(int port, int target, IPAddress? phone = null)
        {
            this.target = target;
            address = phone ?? IPAddress.Loopback;
            listener = new(IPAddress.Loopback, port);
            listener.Start();
            _ = Accept();
        }

        /// 0: Hier antwortet niemand.
        public int Target { set => target = value; }

        async Task Accept()
        {
            while (true)
            {
                var a = await listener.AcceptSocketAsync();
                if (target == 0) a.Dispose();
                else _ = Connect(a);
            }
        }

        async Task Connect(Socket a)
        {
            using var b = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                a.NoDelay = b.NoDelay = true;
                await b.ConnectAsync(address, target);
                await Task.WhenAny(Copy(a, b), Copy(b, a));
            }
            catch (SocketException) { }
            a.Dispose();
        }

        async Task Copy(Socket from, Socket to)
        {
            var buffer = new byte[64 * 1024];
            while (await from.ReceiveAsync(buffer) is var n and > 0)
                if (!Hole) for (var sent = 0; sent < n; ) sent += await to.SendAsync(buffer.AsMemory(sent, n - sent));
            if (Hole) await Task.Delay(Timeout.Infinite);   // auch das Auflegen kommt drüben nie an
            to.Shutdown(SocketShutdown.Send);
            await Task.Delay(300);   // die Gegenrichtung darf noch fertig werden
        }

        public void Dispose() => listener.Dispose();
    }

    /// Bluetooth ohne Funk, nachgebaut nach Messungen mit iPhone und Mac: alle 20 ms gehen je Richtung bis zu 512 Byte hinaus, also 25 KB/s,
    /// hier in Paketen von höchstens 180 Byte, und jedes ist rund 25 ms unterwegs. Das System hortet aber noch einiges, bevor es nichts mehr annimmt: der Mac 8 KB, das iPhone 3 KB.
    /// Trennen kann nur der Rechner. Legt das Handy auf oder schläft seine App, erfährt er davon nichts, wie beim echten iPhone.
    /// Und zwei Geräte haben höchstens eine Funkverbindung miteinander: Ein zweites `Open` scheitert, solange die erste steht.
    sealed class Radio(Phone phone)
    {
        int open, line, jammed;
        public int Clashes;
        /// Wie die echte App: richtet sich nach `Findable`, erfährt aber nur mit `Changed` davon.
        public readonly Func<bool> Findable = Follow(phone);
        public volatile bool Late;   // meldet das Handy noch, obwohl es nicht mehr gefunden werden will
        public volatile bool Off;    // Bluetooth am Rechner ist aus
        public int Slow { get; init; } = 300;   // so viele Millisekunden dauert das Verbinden; ein Windows-PC braucht beim ersten Mal 3 bis 4 s

        static Func<bool> Follow(Phone phone)
        {
            var now = phone.Findable;
            phone.Changed += () => now = phone.Findable;
            return () => now;
        }

        /// Ab jetzt nimmt der Funk auf der laufenden Leitung nichts mehr an.
        public void Jam() => jammed = line;

        public async IAsyncEnumerable<Nearby> Scan([EnumeratorCancellation] CancellationToken ct)
        {
            while (true)
            {
                if (!Off && (Findable() || Late)) yield return new("funk", Open);
                await Task.Delay(100, ct);
            }
        }

        async Task<Wire> Open(CancellationToken ct)
        {
            if (Interlocked.Exchange(ref open, 1) == 1)
            {
                Interlocked.Increment(ref Clashes);
                throw new IOException("Mit diesem Handy besteht schon eine Funkverbindung");
            }
            try { await Task.Delay(Slow, ct); }
            catch { open = 0; throw; }
            var (onComputer, onPhone) = Pair(() => open = 0);
            _ = phone.Serve(onPhone);
            return onComputer;
        }

        public (Wire, Wire) Pair(Action? hungUp = null)
        {
            Packets a = new(), b = new();
            line++;
            _ = Carry(a, b, 8_000).ContinueWith(_ => { b.Close(); hungUp?.Invoke(); }, TaskScheduler.Default);
            _ = Carry(b, a, 3_000);
            return (a.Open("funk"), b.Open("funk"));
        }

        async Task Carry(Packets from, Packets to, int most)
        {
            var (mine, hoard, budget) = (line, 0, 0);
            var air = new Queue<(byte[] Data, long Since)>();
            var pump = from.Pump(() => 180, data =>
            {
                lock (air)
                {
                    if (jammed == mine || hoard + data.Length > most) return false;
                    hoard += data.Length;
                    air.Enqueue((data, Stopwatch.GetTimestamp()));
                    return true;
                }
            });
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            for (var more = true; more; )
            {
                await timer.WaitForNextTickAsync();
                lock (air)
                {
                    budget = Math.Min(budget + 512, 1024);
                    while (air.TryPeek(out var next) && next.Data.Length <= budget && Stopwatch.GetElapsedTime(next.Since).TotalMilliseconds > 14)
                    {
                        (hoard, budget) = (hoard - next.Data.Length, budget - next.Data.Length);
                        to.Feed(air.Dequeue().Data);
                    }
                    more = !pump.IsCompleted || air.Count > 0;
                }
                from.Ready();
            }
        }
    }
}
