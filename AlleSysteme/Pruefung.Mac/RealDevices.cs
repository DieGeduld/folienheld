using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace Folienheld.Pruefung;

/// Prüft und misst die Verbindung mit einem echten iPhone, auf dem Pruefung.iOS läuft. Der Mac sagt ihm, was es tun soll.
static partial class Checks
{
    const int PhonePort = 47810, Nowhere = 47990;   // Nowhere: Das Handy horcht im WLAN woanders als der Mac fragt, es bleibt nur Bluetooth
    static string device = "", memory = "";
    static ComputerRadio MacRadio => field ??= new() { Log = print };   // erst, wenn ein Teil Bluetooth braucht: Dann fragt macOS um Erlaubnis

    public static async Task<int> RunDevices(Action<string> output, string phone, string file, string[] only)
    {
        (print, device, memory) = (output, phone, file);
        foreach (var part in (Func<Task>[])[WlanPairing, WlanTraffic, WlanReturn, RadioPairing, RadioTraffic, RadioLoad, RadioReturn, RealSwitch])
        {
            if (!only.Contains(part.Method.Name)) continue;
            print($"— {part.Method.Name}");
            try { await part(); }
            catch (Exception e) { Check(part.Method.Name, false, e.ToString()); }
        }
        print(failed == 0 ? "Alles in Ordnung." : $"{failed} Prüfungen fehlgeschlagen.");
        return failed;
    }

    /// Der Rechner in diesem Test und was das Handy ihm sagt
    sealed class Desk : IAsyncDisposable
    {
        public readonly Computer Computer;
        public readonly ConcurrentQueue<int> Orders = new();
        public event Action<int, long>? Echo;
        readonly Channel<string[]> said = Channel.CreateUnbounded<string[]>();
        readonly CancellationTokenSource end = new();
        readonly Task running;

        public Desk(bool wlan = true, bool bluetooth = true, bool fresh = false, int port = PhonePort, IPAddress? typed = null, bool log = false)
        {
            if (fresh) File.Delete(memory);
            Computer = new("Mac", File.Exists(memory) ? File.ReadAllBytes(memory) : null, d => File.WriteAllBytes(memory, d), port)
            {
                Typed = typed,
                Bluetooth = bluetooth ? MacRadio.Scan : null,
                Networks = wlan ? Finder.Networks : () => [],
                Log = log ? t => print($"   {DateTime.Now:HH:mm:ss.fff} {t}") : null
            };
            Computer.Received += m =>
            {
                var at = Stopwatch.GetTimestamp();
                if (m is Laser l) Echo?.Invoke((int)Math.Round(l.X * 1e6), at);
                else if (m is GoTo g) { Orders.Enqueue(g.Slide); _ = Computer.Send(new State(Phase.Showing, "antwort", Slide: g.Slide)); }
                else if (m is Choose c) said.Writer.TryWrite(c.Presentation.Split('|'));
            };
            running = Computer.Run(end.Token);
        }

        public void Tell(string order) => _ = Computer.Send(new Problem(order));

        /// Wartet auf eine bestimmte Auskunft des Handys und übergeht andere.
        public async Task<string[]> Said(string what, double seconds)
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            while (true) if (await said.Reader.ReadAsync(patience.Token) is var text && text[0] == what) return text;
        }

        public async ValueTask DisposeAsync()
        {
            await end.CancelAsync();
            await running;
        }
    }

    /// Öffnet die Testapp. Läuft sie schon, kommt sie nur nach vorn, außer bei `restart`. Mit „sim:“ vor der Kennung ist es der Simulator.
    static async Task Launch(bool restart, int port, string code = "ohne", params string[] more)
    {
        string[] how = ["handy", $"{port}", code, .. more];
        string[] command = device.StartsWith("sim:")
            ? ["simctl", "launch", .. restart ? (string[])["--terminate-running-process"] : [], device[4..], "at.folienheld.pruefung", .. how]
            : ["devicectl", "device", "process", "launch", "--device", device, .. restart ? (string[])["--terminate-existing"] : [], "at.folienheld.pruefung", .. how];
        using var p = Process.Start(new ProcessStartInfo("/usr/bin/xcrun", command) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var (o, e) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new IOException($"Testapp nicht geöffnet: {await o} {await e}");
    }

    static string Spread(List<double> times)
    {
        times.Sort();
        return times.Count == 0 ? "nichts" : $"meist {times[times.Count / 2]:0} ms, 95 % unter {times[(int)((times.Count - 1) * 0.95)]:0} ms, höchstens {times[^1]:0} ms, {times.Count}-mal";
    }

    static int echo;   // läuft durch, sonst zählte ein später Punkt beim nächsten Mal

    /// Hin und zurück: ein Stand zum Handy, von dort sofort ein Laserpunkt mit derselben Nummer. Kommt der nächste Punkt, bevor einer weg ist, zählt nur der neue.
    static async Task<List<double>> Echoes(Desk desk, int count, Func<int> gap, Task? until = null)
    {
        var sent = new ConcurrentDictionary<int, long>();
        var times = new ConcurrentQueue<double>();
        void Note(int i, long at) { if (sent.TryGetValue(i, out var t)) times.Enqueue(Stopwatch.GetElapsedTime(t, at).TotalMilliseconds); }
        desk.Echo += Note;
        for (; count > 0 && until?.IsCompleted != true; count--)
        {
            sent[++echo] = Stopwatch.GetTimestamp();
            _ = desk.Computer.Send(new State(Phase.Showing, "echo", Slide: echo));
            await Task.Delay(gap());
        }
        await Task.Delay(500);
        desk.Echo -= Note;
        return [.. times];
    }

    static async Task Pair(Desk desk, int port, double limit)
    {
        desk.Computer.Pair();
        await Until(() => desk.Computer.Code is not null, 2);
        await Task.Delay(1500);   // so lange braucht man, bis die Kamera offen ist
        await Launch(true, port, desk.Computer.Code!, "frisch");
        await Until(() => desk.Computer.Asking is not null, 60);   // beim ersten Mal fragt das Handy erst nach Erlaubnis
        var number = desk.Computer.Asking?.Number;
        if (desk.Computer.Asking is { } question) desk.Computer.Answer(question, true);
        var connected = await Until(() => desk.Computer.Peer is not null, 10);
        var there = await desk.Said("da", 5);
        Check("Gekoppelt und verbunden, beide zeigten dieselbe Zahl", connected < limit && there[3] == number, $"Zahl {there[4]} ms nach dem Lesen des Codes, verbunden {connected:0} ms nach dem Bestätigen, {Way(desk)}");
    }

    static string Way(Desk desk) => $"{desk.Computer.PeerRoute} {(desk.Computer.PeerRoute == Route.Wlan ? desk.Computer.Peer?.Address : "")}";

    /// Testapp frisch geöffnet und verbunden, nur über WLAN oder nur über Bluetooth
    static async Task<Desk> Connected(bool wlan)
    {
        await Launch(true, wlan ? PhonePort : Nowhere);   // vor `Desk`, sonst meldete sich dort noch die alte App
        var desk = new Desk(wlan, !wlan);
        try
        {
            await desk.Said("da", 20);
            return desk;
        }
        catch { await desk.DisposeAsync(); throw; }
    }

    static async Task WlanPairing()
    {
        await using var desk = new Desk(bluetooth: false, fresh: true, log: true);
        await Pair(desk, PhonePort, 2000);
    }

    static Task WlanTraffic() => Traffic(true, 300_000, 60, 100);
    static Task RadioTraffic() => Traffic(false, 76_000, 150, 400);

    static async Task Traffic(bool wlan, int size, double usual, double busy)
    {
        await using var desk = await Connected(wlan);
        var dense = await Echoes(desk, 600, () => 16);
        Check("Laserpunkt hin und zurück, 60-mal je Sekunde", dense.Count > 300 && Median(dense) < usual, $"{Way(desk)}: {Spread(dense)}");

        // Nach Ruhe: Hier zeigt sich, ob ein Funkteil eingeschlafen ist.
        desk.Tell("selten 15");
        var tapped = (await desk.Said("selten", 60))[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToList();
        Check("Antippen nach 1 bis 2 s Ruhe, bis die Antwort da ist", tapped.Count == 15 && Median(tapped) < usual * 2, Spread(tapped));
        var rare = await Echoes(desk, 15, () => System.Random.Shared.Next(1200, 2200));
        Check("Neuer Stand nach 1 bis 2 s Ruhe, hin und zurück", rare.Count == 15 && Median(rare) < 400, Spread(rare));

        List<double> pictures = [], during = [];
        var same = true;
        for (var i = 1; i <= 3; i++)
        {
            var jpeg = Random(size);
            var at = Stopwatch.GetTimestamp();
            _ = desk.Computer.Send(new SlideImage("d", i) { Jpeg = jpeg });
            var arrival = Arrive();
            during.AddRange(await Echoes(desk, 3000, () => wlan ? 10 : 100, arrival));
            var (picture, time) = await arrival;
            pictures.Add(time);
            same &= picture == Convert.ToHexString(SHA256.HashData(jpeg));
            async Task<(string, double)> Arrive() => ((await desk.Said("bild", 30))[2], Stopwatch.GetElapsedTime(at).TotalMilliseconds);
        }
        Check($"Folienbild mit {size / 1000} KB, dreimal unverändert", same, string.Join(", ", pictures.Select(p => $"{p / 1000:0.00} s")));
        Check("Stand und Laserpunkt überholen das Bild", during.Count > 0 && Median(during) < busy, Spread(during));
    }

    /// 1 Minute lang Folienbilder, dazwischen so viele Stände und Laserpunkte, dass der Funk ausgelastet ist
    static async Task RadioLoad()
    {
        await using var desk = await Connected(wlan: false);
        var losses = 0;
        desk.Computer.Changed += () => { if (desk.Computer.Peer is null) losses++; };
        desk.Computer.Log = t => print($"   {DateTime.Now:HH:mm:ss.fff} {t}");
        List<double> pictures = [], during = [];
        for (var since = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(since).TotalSeconds < 60; )
        {
            var at = Stopwatch.GetTimestamp();
            _ = desk.Computer.Send(new SlideImage("d", 1) { Jpeg = Random(76_000) });
            var arrival = desk.Said("bild", 20);
            during.AddRange(await Echoes(desk, 3000, () => 10, arrival));
            await arrival;
            pictures.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
        }
        Check("1 Minute Dauerlast über Bluetooth ohne Abriss", losses == 0, $"{pictures.Count} Bilder, {Spread(pictures)}; Stand und Laserpunkt dabei {Spread(during)}");

        // Wie viele Punkte hortet das iPhone, wenn der Funk nicht nachkommt?
        var points = new ConcurrentQueue<(int Number, long At)>();
        desk.Echo += (n, at) => points.Enqueue((n, at));
        desk.Tell("flut");
        await Until(() => points.Any(p => p.Number == 2000), 5);
        await Task.Delay(300);
        Check("Vom Laserpointer zählt nur der neueste Punkt", points.LastOrDefault().Number == 2000 && points.Count < 100, $"{points.Count} von 2000 übertragen, in {Stopwatch.GetElapsedTime(points.First().At, points.Last().At).TotalMilliseconds:0} ms");
    }

    static double Median(List<double> times) => times.Count == 0 ? double.PositiveInfinity : times.Order().ElementAt(times.Count / 2);

    static Task WlanReturn() => Return(true, 1000);
    static Task RadioReturn() => Return(false, 2500);

    /// App verlassen und nach 2 s wieder öffnen, dann App beenden und neu öffnen
    static async Task Return(bool wlan, double limit)
    {
        await using var desk = await Connected(wlan);
        var port = wlan ? PhonePort : Nowhere;
        List<double> notices = [], returns = [], starts = [];
        var restarted = 0;
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(500);
            desk.Tell("raus");
            notices.Add(await Until(() => desk.Computer.Peer is null, 6));
            await Task.Delay(2000);
            await Launch(false, port);
            var there = await desk.Said("da", 20);
            returns.Add(double.Parse(there[2]));
            if (there[1] != "Rückkehr") restarted++;
        }
        Check("Zurück in der App: 10-mal wieder verbunden", restarted == 0 && returns.All(t => t < limit), $"{Way(desk)}: {Spread(returns)}{(restarted > 0 ? $", davon {restarted}-mal von iOS beendet" : "")}");
        Check("Der Mac merkt das Verlassen", notices.All(t => t < 1000), Spread(notices));
        for (var i = 0; i < 3; i++)
        {
            await Task.Delay(500);
            await Launch(true, port);
            starts.Add(double.Parse((await desk.Said("da", 20))[2]));
        }
        Check("App neu gestartet: 3-mal wieder verbunden", starts.All(t => t < limit), Spread(starts));
    }

    static async Task RadioPairing()
    {
        await using var desk = new Desk(wlan: false, fresh: true, log: true);
        desk.Computer.Pair();
        await Until(() => desk.Computer.Code is not null, 2);
        await Launch(true, Nowhere, desk.Computer.Code!, "frisch", "abbrechen");
        await Until(() => desk.Computer.Asking is not null, 30);
        var noticed = await Until(() => desk.Computer.Asking is null, 10);
        Check("Am Handy abgebrochen: Der Mac merkt es über Bluetooth", noticed < 1500 && desk.Computer.Known.Count == 0, $"{noticed:0} ms, davon 1 s Wartezeit am Handy");
        await Pair(desk, Nowhere, 3000);
    }

    /// Bluetooth, dann kommt das WLAN dazu, dann reißt es ab. Zwischen Mac und Handy sitzt im WLAN ein Relay.
    static async Task RealSwitch()
    {
        IPAddress address;
        await using (var first = await Connected(wlan: true)) address = IPAddress.Parse(first.Computer.Peer!.Address!);
        using var relay = new Relay(Nowhere, 0, address);
        await using var desk = new Desk(wlan: false, port: Nowhere, typed: IPAddress.Loopback, log: true);
        var radioFirst = await Until(() => desk.Computer.PeerRoute == Route.Bluetooth, 15);
        Check("Ohne WLAN springt Bluetooth ein", radioFirst < 6000, $"nach {radioFirst / 1000:0.0} s");
        await Task.Delay(1000);
        const int count = 800;
        desk.Tell($"befehle {count} 12");
        await Until(() => desk.Orders.Count > 100, 5);
        var gaps = 0;
        desk.Computer.Changed += () => { if (desk.Computer.Peer is null) gaps++; };
        relay.Target = PhonePort;
        var switched = await Until(() => desk.Computer.PeerRoute == Route.Wlan, 10);
        await Until(() => desk.Orders.Count >= count, 20);
        await Task.Delay(500);
        Check("Wechsel ins WLAN ohne Lücke, jeder Befehl genau einmal und in der Reihenfolge", gaps == 0 && desk.Orders.SequenceEqual(Enumerable.Range(1, count)), $"nach {switched / 1000:0.0} s, {desk.Orders.Count} von {count}");

        relay.Hole = true;
        var torn = await Until(() => desk.Computer.PeerRoute == Route.Bluetooth, 20);
        Check("WLAN reißt ab: weiter über Bluetooth", torn < 8000, $"nach {torn / 1000:0.0} s, davon 4 s bis zum Bemerken");
    }
}
