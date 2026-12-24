// Prüft die Teile des Prototyps, die ohne Geräte prüfbar sind. Endet mit Code 1, wenn etwas nicht stimmt.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Probe;

const int Port = 47900;   // nicht der echte Anschluss, damit eine laufende Probe-App nicht stört
var failed = 0;
void Check(string what, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "✓" : "✗")} {what}{(detail == "" ? "" : $" ({detail})")}");
    if (!ok) Interlocked.Increment(ref failed);
}
async Task<double> Until(Func<bool> done, double seconds)
{
    var since = Stopwatch.GetTimestamp();
    while (!done() && Stopwatch.GetElapsedTime(since).TotalSeconds < seconds) await Task.Delay(5);
    return done() ? Stopwatch.GetElapsedTime(since).TotalMilliseconds : double.NaN;
}

// 1. Bonjour-Antworten lesen: PTR mit Verweis auf einen früheren Namen, dann die Adresse
byte[] reply = [0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 1,
    9, .. "_fh-probe"u8, 4, .. "_tcp"u8, 5, .. "local"u8, 0, 0, 12, 0, 1, 0, 0, 0, 120, 0, 9, 6, .. "iPhone"u8, 0xC0, 12,
    6, .. "iPhone"u8, 5, .. "local"u8, 0, 0, 1, 0x80, 1, 0, 0, 0, 120, 0, 4, 192, 168, 1, 23];
Check("Bonjour-Antwort gelesen", Finder.Addresses(reply) is [var found] && found.ToString() == "192.168.1.23");
Check("Abgeschnittene Antworten stürzen nicht ab", Enumerable.Range(0, reply.Length).All(n => Finder.Addresses(reply[..n]) is null or []));
var foreign = (byte[])reply.Clone(); foreign[13] = (byte)'x';
Check("Fremde Dienste werden übergangen", Finder.Addresses(foreign) is null);

// 2. bis 6. laufen gleichzeitig, weil sie nichts miteinander teilen
var parts = Task.WhenAll(Task.Run(Links), Task.Run(SilentPhone), Task.Run(Heartbeat), Task.Run(Radio));
Gestures();
parts.Wait();   // nicht await: Das setzte auf dem Oberflächen-Thread fort, dessen Schleife hier schon beendet ist
Console.WriteLine(failed == 0 ? "Alles in Ordnung." : $"{failed} Prüfungen fehlgeschlagen.");
return failed == 0 ? 0 : 1;

// 2.
async Task Links()
{
    // Verbinden, Daten übertragen, Wege prüfen, ohne die Verbindung zu stören
    var log = new List<string>();
    void Log(string s) { lock (log) log.Add(s); }
    bool Logged(string s) { lock (log) return log.Any(l => l.Contains(s)); }
    var phone = new PhoneLink("Handy", Port);
    var received = new TaskCompletionSource<byte[]>();
    phone.Changed += c => { if (c is not null) c.Received += (kind, body) => { if (kind == Kind.Image) received.TrySetResult(body); }; };
    var pc = new PcLink("Rechner", Log, Port) { Typed = IPAddress.Loopback };
    using var end = new CancellationTokenSource();
    phone.Start();
    var running = Task.Run(() => pc.Run(end.Token));
    var first = await Until(() => pc.Current is not null && phone.Current is not null, 5);
    Check("Verbunden", first < 3000, $"{first:0} ms");
    var picture = new byte[100_000];
    new Random(1).NextBytes(picture);
    pc.Current!.Send(Kind.Image, picture);
    Check("100 KB kommen unverändert an", await Task.WhenAny(received.Task, Task.Delay(2000)) == received.Task && received.Task.Result.SequenceEqual(picture));
    var before = pc.Current;
    await pc.TestRoutes();
    Check("Bonjour findet das Handy (über den Systemdienst des Macs)", Logged("Weg Bonjour: klappt"), log.First(l => l.StartsWith("Weg Bonjour")));
    Check("Getippte Adresse klappt", Logged("Weg getippte Adresse: klappt"));
    await Task.Delay(1500);
    Check("Wege prüfen stört die Verbindung nicht, mehrere Wege streiten nicht", pc.Current == before && pc.Drops == 0, $"{pc.Drops} Abbrüche");
    Check("Laufzeit gemessen", pc.Current!.RoundTrip is >= 0 and < 50, $"{pc.Current.RoundTrip:0.0} ms");

    // App schließen und wieder öffnen
    var times = new List<double>();
    for (var i = 0; i < 20; i++)
    {
        phone.Stop("App im Hintergrund");
        await Until(() => pc.Current is null, 2);
        await Task.Delay(Random.Shared.Next(50, 700));
        phone.Start();
        times.Add(await Until(() => pc.Current is not null && phone.Current is not null, 5));
    }
    times.Sort();
    Check("20-mal zurück in die App, immer unter 1 s", times.All(t => t < 1000), $"meist {times[10]:0} ms, höchstens {times[^1]:0} ms");

    // Müll und halbe Verbindungen dürfen das Handy nicht aus dem Tritt bringen
    before = pc.Current;
    foreach (byte[] junk in new byte[][] { [], [1, 2, 3], [0xFF, 0xFF, 0xFF, 0xFF, 1], [0x7F, 0, 0, 0, 1, 9], [0, 0, 0, 2, 1, 99, 1], [.. "GET / HTTP/1.1\r\n\r\n"u8] })
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, Port);
        await client.GetStream().WriteAsync(junk);
        await Task.Delay(30);
    }
    Check("Kaputte Pakete stören nicht", pc.Current == before && phone.Current is not null);
    end.Cancel();
    await running;
    phone.Stop("Ende");
}

// 3. Handy verschwindet ohne Abschied (Funkloch): nach 4 s erkannt, danach sofort neu verbunden
async Task SilentPhone()
{
    const int port = Port + 1;
    var log = new List<string>();
    var pc = new PcLink("Rechner", s => { lock (log) log.Add(s); }, port) { Typed = IPAddress.Loopback };
    using var end = new CancellationTokenSource();
    var silent = new TcpListener(IPAddress.Loopback, port);
    silent.Start();
    var running = Task.Run(() => pc.Run(end.Token));
    var mute = new Connection(await silent.AcceptSocketAsync());
    await mute.Answer("stummes Handy", default);
    silent.Stop();
    await Until(() => pc.Current is not null, 2);
    var silence = await Until(() => pc.Current is null, 8);
    string reason; lock (log) reason = log.LastOrDefault(l => l.StartsWith("Verbindung beendet")) ?? "";
    Check("Stummes Handy erkannt", silence is > 3500 and < 5500 && reason.EndsWith("4 s nichts gehört"), $"{silence / 1000:0.0} s, {reason}");
    GC.KeepAlive(mute);   // sonst schließt die Speicherbereinigung die Verbindung schon vorher
    var phone = new PhoneLink("Handy", port);
    phone.Start();
    var again = await Until(() => pc.Current is not null && phone.Current is not null, 5);
    Check("Danach wieder verbunden", again < 1000, $"{again:0} ms");
    phone.Stop("App im Hintergrund");
    var blocker = new TcpListener(IPAddress.Any, port);
    blocker.Start();
    phone.Start();
    await Task.Delay(300);
    blocker.Stop();
    var late = await Until(() => pc.Current is not null && phone.Current is not null, 5);
    Check("Anschluss kurz belegt: Handy versucht es weiter", late < 1500, $"{late:0} ms");
    end.Cancel();
    await running;
    phone.Stop("Ende");
}

// 4. Lebenszeichen: alle 100 ms, mit Laserpointer alle 30 ms. Hält auf Windows den WLAN-Adapter wach.
async Task Heartbeat()
{
    var listener = new TcpListener(IPAddress.Loopback, Port + 2);
    listener.Start();
    using var client = new TcpClient();
    await client.ConnectAsync(IPAddress.Loopback, Port + 2);
    var link = new Connection(await listener.AcceptSocketAsync());
    listener.Stop();
    var running = link.Run();
    var stream = client.GetStream();
    async Task<double> Beats()   // je Sekunde; ein Lebenszeichen ist 13 Byte lang, anderes kommt hier nicht an
    {
        await Task.Delay(100);
        while (stream.DataAvailable) _ = await stream.ReadAsync(new byte[4096]);
        await Task.Delay(900);
        return await stream.ReadAsync(new byte[4096]) / 13 / 0.9;
    }
    var idle = await Beats();
    await stream.WriteAsync((byte[])[0, 0, 0, 16, (byte)Kind.Laser, .. new byte[16]]);
    var laser = await Beats();
    await stream.WriteAsync((byte[])[0, 0, 0, 0, (byte)Kind.LaserUp]);
    var after = await Beats();
    Check("Lebenszeichen schneller, solange der Laserpointer an ist", idle is > 6 and < 12 && laser is > 20 and < 40 && after is > 6 and < 12, $"{idle:0}, {laser:0}, {after:0} je Sekunde");
    client.Close();
    await running;
}

// 5. Bluetooth ohne Funk: Stücke von 20 Byte, und jedes dritte wird erst beim zweiten Versuch angenommen
async Task Radio()
{
    Packets onPhone = new(), onPc = new();
    int sent = 0, asked = 0, biggest = 0;
    var slow = false;
    Func<byte[], bool> Over(Packets from, Packets to) => data =>
    {
        if (Interlocked.Increment(ref asked) % (slow ? 2 : 3) == 0) { _ = Task.Delay(slow ? 5 : 1).ContinueWith(_ => from.Ready()); return false; }
        Interlocked.Increment(ref sent);
        biggest = Math.Max(biggest, data.Length);
        to.Feed(data);
        return true;
    };
    _ = onPhone.Pump(() => 20, Over(onPhone, onPc));
    _ = onPc.Pump(() => 20, Over(onPc, onPhone));
    var phone = new PhoneLink("Handy", Port + 3);
    var received = new TaskCompletionSource<byte[]>();
    phone.Changed += c => { if (c is not null) c.Received += (kind, body) => { if (kind == Kind.Image) received.TrySetResult(body); }; };
    async Task<bool> Arrives(byte[] picture) => await Task.WhenAny(received.Task, Task.Delay(15_000)) == received.Task && received.Task.Result.SequenceEqual(picture);
    var serving = phone.Serve(new Connection(onPhone.Input, onPhone.Output, TimeSpan.FromSeconds(1)));
    var pc = new Connection(onPc.Input, onPc.Output, TimeSpan.FromSeconds(1));
    await pc.Greet("Rechner", true, default);
    var running = pc.Run();
    var picture = new byte[20_000];
    new Random(3).NextBytes(picture);
    pc.Send(Kind.Image, picture);
    Check("Bluetooth: 20 KB kommen in kleinen Stücken unverändert an", await Arrives(picture) && biggest == 20, $"{sent} Pakete, {asked - sent}-mal abgelehnt");
    pc.Send(Kind.Laser, new byte[16]);
    await Task.Delay(300);
    var before = sent;
    await Task.Delay(1500);
    Check("Bluetooth: Lebenszeichen nur jede Sekunde, auch mit Laserpointer", sent - before is >= 4 and <= 10, $"{sent - before} Pakete in 1,5 s");
    (slow, received) = (true, new());
    var since = Stopwatch.GetTimestamp();
    pc.Send(Kind.Image, picture);
    Check("Bluetooth: Ein Bild darf länger als 4 s brauchen", await Arrives(picture) && Stopwatch.GetElapsedTime(since) > Connection.Silence && !running.IsCompleted, $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s");
    slow = false;
    phone.Stop("App im Hintergrund");
    var bye = await Until(() => running.IsCompleted && serving.IsCompleted, 3);
    Check("Bluetooth: Abschied kommt sofort an", bye < 500 && await running == "Gegenseite hat getrennt", $"{bye:0} ms");
}

// 6. Laser-Geste
void Gestures()
{
    AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
    using var gestures = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    Dispatcher.UIThread.Post(async () =>
    {
        var pad = new LaserPad();
        var window = new Window { Width = 320, Height = 180, Content = pad };
        window.Show();
        List<(double X, double Y)> points = [];
        int on = 0, off = 0;
        pad.Moved += (x, y) => points.Add((x, y));
        pad.Activated += () => on++;
        pad.Lifted += () => off++;

        var view = new PhoneView();
        var screen = new Window { Width = 390, Height = 760, Content = view };
        screen.Show();
        var slide = view.GetVisualDescendants().OfType<LaserPad>().Single().Bounds;
        Check("Folie im Hochformat unverzerrt", Math.Abs(slide.Width / slide.Height - 16.0 / 9) < 0.01, $"{slide.Width:0} × {slide.Height:0}");
        screen.Close();

        window.MouseDown(new(50, 50), MouseButton.Left);
        window.MouseMove(new(120, 50));
        await Task.Delay(350);
        window.MouseUp(new(120, 50), MouseButton.Left);
        Check("Wischen schaltet den Laserpointer nicht ein", on == 0 && points.Count == 0);

        window.MouseDown(new(160, 90), MouseButton.Left);
        await Task.Delay(120);
        Check("Vor 200 ms noch aus", on == 0);
        await Task.Delay(480);
        Check("Nach 200 ms an, sendet auch bei ruhendem Finger", on == 1 && points.Count is > 5 and < 16, $"{points.Count} Punkte in 0,4 s");
        window.MouseMove(new(240, 45));
        await Task.Delay(60);
        Check("Punkt folgt dem Finger", Math.Abs(points[^1].X - 0.75) < 0.01 && Math.Abs(points[^1].Y - 0.25) < 0.01, $"{points[^1]}");
        window.MouseUp(new(240, 45), MouseButton.Left);
        var last = points.Count;
        await Task.Delay(150);
        Check("Loslassen schaltet aus", off == 1 && points.Count == last);

        window.MouseDown(new(160, 90), MouseButton.Left);
        await Task.Delay(300);
        pad.Release();   // so endet er auch bei Verbindungsabbruch
        last = points.Count;
        await Task.Delay(150);
        window.MouseMove(new(100, 90));
        Check("Verbindungsabbruch schaltet aus, der liegende Finger nicht wieder ein", on == 2 && off == 2 && points.Count == last);
        gestures.Cancel();
    });
    Dispatcher.UIThread.MainLoop(gestures.Token);

}
