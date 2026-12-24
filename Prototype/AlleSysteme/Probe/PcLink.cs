using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Probe;

/// Rechner-Seite: sucht das Handy auf allen Wegen gleichzeitig und verbindet sich nach jedem Abbruch von selbst neu.
public sealed class PcLink(string name, Action<string> log, int port = PhoneLink.Port)
{
    /// Von Hand eingetippte Adresse, falls das Netz die Suche unterdrückt.
    public IPAddress? Typed { get; set; }
    public Connection? Current { get; private set; }
    public int Drops { get; private set; }
    /// Kommt auf einem Hintergrund-Thread an.
    public event Action<Connection?>? Changed;

    public async Task Run(CancellationToken ct = default)
    {
        IPAddress? last = null;
        while (!ct.IsCancellationRequested)
        {
            var since = Stopwatch.GetTimestamp();
            Connection c; string route;
            try { (c, last, route) = await Find(last, ct); }
            catch (OperationCanceledException) { return; }
            log($"Verbindung: {c.Peer} ({last}) über {route} nach {Stopwatch.GetElapsedTime(since).TotalSeconds:0.00} s");
            Current = c;
            Changed?.Invoke(c);
            using (ct.Register(() => c.Close("Programm beendet"))) log($"Verbindung beendet: {await c.Run()}");
            Drops++;
            Current = null;
            Changed?.Invoke(null);
        }
    }

    async Task<(Connection, IPAddress, string)> Find(IPAddress? last, CancellationToken ct)
    {
        using var done = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var gate = new SemaphoreSlim(1);
        (Connection, IPAddress, string)? won = null;

        async Task Try(IPAddress ip, string route)
        {
            var (socket, _) = await Dial(ip, 1, done.Token);
            if (socket is null) return;
            var c = new Connection(socket);
            try
            {
                await gate.WaitAsync(done.Token);   // immer nur eine Anmeldung: Das Handy ersetzt sonst die eine durch die andere
                try
                {
                    using var patience = CancellationTokenSource.CreateLinkedTokenSource(done.Token);
                    patience.CancelAfter(1500);
                    await c.Greet(name, session: true, patience.Token);
                    won = (c, ip, route);
                    done.Cancel();
                    return;
                }
                finally { gate.Release(); }
            }
            catch (Exception) { }   // zu spät, stumm oder fremdes Programm
            c.Dispose();
        }

        async Task Keep(int pause, string route, Func<Task<IEnumerable<IPAddress>>> candidates)
        {
            try
            {
                while (true)
                {
                    await Task.WhenAll((await candidates()).Select(ip => Try(ip, route)));
                    await Task.Delay(pause, done.Token);
                }
            }
            catch (OperationCanceledException) { }
        }

        await Task.WhenAll(
            Keep(250, "letzte Adresse", async () => last is null ? [] : [last]),
            Keep(250, "getippte Adresse", async () => Typed is null ? [] : [Typed]),
            Keep(2000, "Hotspot", async () => Gateways()),
            Keep(250, "Bonjour", async () => (await Finder.Browse(TimeSpan.FromSeconds(1), done.Token)).Found));
        return won ?? throw new OperationCanceledException(ct);
    }

    /// Ist das Handy selbst der Hotspot, ist es für den Rechner das Standardgateway. Dann geht es ganz ohne Suche.
    static List<IPAddress> Gateways() => [.. Finder.Networks().Select(n => n.Gateway).OfType<IPAddress>().Distinct()];

    async Task<(Socket?, string)> Dial(IPAddress ip, int seconds, CancellationToken ct)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        end.CancelAfter(TimeSpan.FromSeconds(seconds));
        try { await socket.ConnectAsync(ip, port, end.Token); return (socket, ""); }
        catch (Exception e)
        {
            socket.Dispose();
            return (null, e is SocketException s ? s.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => "abgelehnt: Gerät da, aber keine Probe-App offen",
                SocketError.HostUnreachable or SocketError.NetworkUnreachable => "kein Weg dorthin",
                SocketError.AccessDenied => "vom System verboten",
                var code => code.ToString()
            } : $"keine Antwort in {seconds} s");
        }
    }

    /// Prüft jeden Weg einzeln. Findet Bonjour nichts, klappt aber die getippte Adresse, unterdrückt das Netz nur die Suche.
    /// Klappt auch die nicht, trennt es die Geräte voneinander.
    public async Task TestRoutes()
    {
        var (bonjour, error) = await Finder.Browse(TimeSpan.FromSeconds(3));
        log("Weg Bonjour: " + (bonjour.Count > 0 ? await Check(bonjour) : error is null ? "keine Antwort" : $"Suche nicht möglich ({error})"));
        log("Weg Hotspot: " + await Check(Gateways()));
        log("Weg getippte Adresse: " + (Typed is null ? "nichts eingetippt" : await Check([Typed])));
    }

    async Task<string> Check(List<IPAddress> addresses)
    {
        if (addresses.Count == 0) return "kein Netz";
        var results = await Task.WhenAll(addresses.Select(async ip =>
        {
            var since = Stopwatch.GetTimestamp();
            var (socket, error) = await Dial(ip, 3, default);   // Windows meldet „abgelehnt“ erst nach rund 2 s
            if (socket is null) return (false, $"{ip}: {error}");
            using var c = new Connection(socket);
            using var patience = new CancellationTokenSource(1500);
            try { await c.Greet(name, session: false, patience.Token); }
            catch (Exception) { return (false, $"{ip}: antwortet, ist aber keine Folienheld-Probe"); }
            return (true, $"klappt ({ip}, {Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms)");
        }));
        var good = results.Where(r => r.Item1).ToList();
        return string.Join("; ", (good.Count > 0 ? good : [.. results]).Select(r => r.Item2));
    }
}
