using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using QRCoder;
using SkiaSharp;

namespace Folienheld.Pruefung;

static partial class Checks
{
    const string PhoneApp = "at.folienheld.handy";

    /// Ein nachgemachtes Handy auf diesem Mac. handy.sh oder android.sh haben die App vorher gebaut und installiert.
    abstract class Device
    {
        public abstract string Name { get; }
        /// Öffnet die App oder holt sie nach vorn. Liefert ihre Prozessnummer.
        public abstract Task<string> Open(bool fresh = false);
        /// Gibt ihr einen QR-Code zu lesen.
        public abstract Task Scan(string code);
        public abstract Task Kill();
        /// Eine andere App kommt nach vorn.
        public abstract Task Leave();
        public abstract Task Picture(string file);
        public abstract Task Dark(bool on);
        /// Verbrauchte Rechenzeit in Sekunden
        public abstract Task<double> Processor(string pid);

        protected async Task<string> Run(string program, string[] what, bool may = false)
        {
            using var p = Process.Start(new ProcessStartInfo(program, what) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var (text, trouble) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            await p.WaitForExitAsync();
            if (p.ExitCode != 0 && !may) Check($"{Name}: {string.Join(' ', what.Take(3))}", false, await trouble);
            return await text;
        }
    }

    sealed class IPhone(string device) : Device
    {
        public override string Name => "Simulator";
        Task<string> Sim(params string[] what) => Run("xcrun", ["simctl", .. what], may: what[0] == "terminate");   // beenden darf man auch, was nicht läuft

        async Task<string> Launch(params string[] with)
        {
            var output = AppContext.BaseDirectory;
            return (await Sim(["launch", $"--stdout={output}handy.txt", $"--stderr={output}handy-fehler.txt", device, PhoneApp, .. with])).Split(' ')[^1].Trim();
        }

        public override Task<string> Open(bool fresh) => fresh ? Launch("frisch") : Launch();

        /// Eine Kamera gibt es dort nicht, die Testfassung nimmt den Code beim Start entgegen.
        public override async Task Scan(string code)
        {
            await Kill();
            await Launch($"code={code}");
        }

        public override Task Kill() => Sim("terminate", device, PhoneApp);
        public override Task Leave() => Sim("launch", device, "com.apple.Preferences");   // braucht im Simulator ein paar Sekunden
        public override Task Picture(string file) => Sim("io", device, "screenshot", file);
        public override Task Dark(bool on) => Sim("ui", device, "appearance", on ? "dark" : "light");

        public override async Task<double> Processor(string pid)
        {
            var parts = (await Run("ps", ["-o", "time=", "-p", pid])).Trim().Split(':');
            return parts.Length < 2 ? double.NaN : int.Parse(parts[^2]) * 60 + double.Parse(parts[^1], CultureInfo.InvariantCulture);
        }
    }

    /// `adb` steht im Pfad und meint über ANDROID_SERIAL den Emulator, dafür sorgt android.sh. Dessen Netz ist abgeschottet, deshalb die Brücke.
    /// `camera`: Das Bild in dieser Datei sieht seine Kamera.
    sealed class Android(string camera) : Device
    {
        public override string Name => "Android";
        Task<string> Shell(params string[] what) => Run("adb", ["shell", .. what]);

        public override async Task<string> Open(bool fresh = false)
        {
            if (fresh)
            {
                await Wlan(true);
                await Shell("pm", "clear", PhoneApp);
                await Allow(true);
            }
            await Shell("am", "start", "-W", "-n", $"{PhoneApp}/at.folienheld.Start");
            return (await Shell("pidof", PhoneApp)).Trim();
        }

        /// Beim Verbieten beendet Android die App. Die für Bluetooth gibt es erst ab Android 12.
        public async Task Allow(bool all)
        {
            foreach (var right in (string[])["CAMERA", "BLUETOOTH_ADVERTISE", "BLUETOOTH_CONNECT"]) await Shell("pm", all ? "grant" : "revoke", PhoneApp, $"android.permission.{right}", "||", "true");
        }

        public override async Task Scan(string code)
        {
            using var data = QRCodeGenerator.GenerateQrCode(code, QRCodeGenerator.ECCLevel.M);
            using var qr = SKImage.FromEncodedData(new PngByteQRCode(data).GetGraphic(8));
            using var picture = new SKBitmap(1280, 960);
            using (var canvas = new SKCanvas(picture))
            {
                canvas.Clear(SKColors.Gray);
                canvas.DrawImage(qr, SKRect.Create(45, 320, 320, 320));   // Die Kamera sieht nur den linken Teil, je nach Android verschieden viel.
            }
            using var png = picture.Encode(SKEncodedImageFormat.Png, 100);
            await File.WriteAllBytesAsync(camera, png.ToArray());
            await Tap("Rechner koppeln");
        }

        /// Wo etwas steht, das so beginnt. Vorleseprogramme finden es auf demselben Weg.
        async Task<int[]?> Place(string text)
        {
            await Shell("uiautomator", "dump", "/data/local/tmp/ui.xml");
            var all = XDocument.Parse(await Shell("cat", "/data/local/tmp/ui.xml")).Descendants("node");
            var found = all.LastOrDefault(n => new[] { "text", "content-desc" }.Any(a => n.Attribute(a)?.Value.StartsWith(text, StringComparison.OrdinalIgnoreCase) == true));
            return found is null ? null : [.. Regex.Matches(found.Attribute("bounds")!.Value, "[0-9]+").Select(m => int.Parse(m.Value))];
        }

        /// Tippt auf den nachgemachten Touchscreen. `input tap` ginge nur auf neuen Geräten: Auf alten gibt es sich nicht als Finger aus, und Avalonia
        /// übergeht es.
        public async Task Tap(string text)
        {
            await Until(text);
            if (await Place(text) is not { } p) { Check($"Android: „{text}“ ist zu sehen", false); return; }
            foreach (var down in (string[])["1", "0"]) await Run("adb", ["emu", "event", "mouse", $"{(p[0] + p[2]) / 2}", $"{(p[1] + p[3]) / 2}", "0", down]);
        }

        /// Wartet, bis das zu lesen ist.
        public async Task<bool> Until(string text, double seconds = 10)
        {
            var since = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(since).TotalSeconds < seconds) if (await Place(text) is not null) return true;
            return false;
        }

        /// Wartet, bis eine andere App vorn ist.
        public async Task<bool> Away()
        {
            for (var i = 0; i < 10; i++, await Task.Delay(500))
                if ((await Shell("dumpsys", "activity", "activities")).Split('\n').FirstOrDefault(l => l.Contains("ResumedActivity")) is { } front && !front.Contains(PhoneApp)) return true;
            return false;
        }

        public Task Back() => Shell("input", "keyevent", "BACK");

        public Task Bluetooth(bool on) => Shell("cmd", "bluetooth_manager", on ? "enable" : "disable");

        /// Mit der Brücke erreicht der Rechner das Handy im WLAN, ohne sie nur über Bluetooth.
        public async Task Wlan(bool on)
        {
            if (on) { await Run("adb", ["forward", $"tcp:{Phone.Port}", $"tcp:{Phone.Port}"]); return; }
            await Run("adb", ["forward", "--remove-all"]);
            await Run("adb", ["reconnect"]);   // kappt auch, was schon verbunden ist
            await Run("adb", ["wait-for-device"]);
        }

        public override Task Kill() => Shell("am", "force-stop", PhoneApp);
        public override Task Leave() => Shell("input", "keyevent", "HOME");
        public override Task Dark(bool on) => Shell("cmd", "uimode", "night", on ? "yes" : "no");

        public override async Task Picture(string file)
        {
            await Shell("screencap", "-p", "/data/local/tmp/bild.png");
            await Run("adb", ["pull", "/data/local/tmp/bild.png", file]);
        }

        public override async Task<double> Processor(string pid)
        {
            var parts = (await Shell("cat", $"/proc/{pid}/stat")).Split(' ');
            return parts.Length < 15 ? double.NaN : (long.Parse(parts[13]) + long.Parse(parts[14])) / 100.0;
        }
    }

    /// Die echte App im nachgemachten Handy gegen die echte App am Rechner, mit nachgebautem PowerPoint. Das Bedienen prüft `UsePhone`, hier geht
    /// es um das, was jedes System anders macht. Bilder landen im Ordner „bilder“.
    static async Task OnDevice(Device device)
    {
        var pictures = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "bilder")).FullName;
        async Task Picture(string name)
        {
            await Task.Delay(700);   // bis sich nichts mehr bewegt
            await device.Picture(Path.Combine(pictures, $"{name}.png"));
        }
        void Say(string what, bool ok, string detail = "") => Check($"{device.Name}: {what}", ok, detail);

        await device.Dark(false);
        var desk = new Desk();
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var station = new Station(desk, log.Enqueue, phone: IPAddress.Loopback);
        var asked = 0;
        station.Computer.Received += m => { if (m is NeedImages) asked++; };
        station.Start();
        var computer = station.Computer;
        await device.Open(fresh: true);
        await Task.Delay(5000);   // nur die Testfassung startet hier so langsam
        await Picture("s1 Start");
        if (device is Android links)
        {
            await links.Tap("Datenschutz");
            Say("„Datenschutz“ öffnet den Browser", await links.Away());
            await device.Open();
        }
        computer.Pair();
        await Until(() => computer.Code is not null);
        await device.Scan(computer.Code!);
        Say("Code angenommen", await Until(() => computer.Asking is not null, 15));
        await Picture("s2 Zahl");
        if (computer.Asking is not { } asking) return;
        computer.Answer(asking, true);
        Say("verbunden", await Until(() => computer.Peer is not null));
        var deck = desk.Office!.Open("Das Sonnensystem.pptx", @"C:\Schule\", Planets());
        Say("bittet um die Folien", await Until(() => asked > 0));
        await Picture("s3 Bereit");
        ((FakeStarter)deck.SlideShowSettings).Run();
        ((FakeView)desk.Office.Shows[0].View).GotoSlide(2);
        await Until(() => station.Show.State.Slide == 2);
        await Picture("s4 Show");
        station.Book.Put(new Demo().Classes.Plans[0]);
        await device.Dark(true);
        await Picture("s5 dunkel");
        await device.Dark(false);

        if (device is Android android)
        {
            await android.Back();
            await Task.Delay(1000);
            Say("Die Zurück-Geste verlässt eine laufende Präsentation nicht", computer.Peer is not null);
            await android.Tap("Weiter");
            Say("„Weiter“ kommt am Rechner an", await Until(() => station.Show.State.Step == 1, 2), $"Aufbau {station.Show.State.Step}");
        }

        // Eine andere App nach vorn und wieder zurück
        await device.Leave();
        Say("verabschiedet sich beim Verlassen", await Until(() => log.Any(t => t.Contains("zu Ende")), 15) && log.Last(t => t.Contains("zu Ende")).Contains("Farewell"));
        await Task.Delay(3000);
        var since = Stopwatch.GetTimestamp();
        var pid = await device.Open();
        Say("nach der Rückkehr wieder verbunden", await Until(() => computer.Peer is not null, 8), $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s ab dem Öffnen");

        // Verbrauch, wenn niemand etwas tut
        var before = await device.Processor(pid);
        await Task.Delay(8000);
        var used = await device.Processor(pid) - before;
        Say("braucht in Ruhe kaum Rechenzeit", used < 0.4, $"{used:0.00} s in 8 s");

        await device.Kill();
        await Until(() => computer.Peer is null, 6);
        asked = 0;
        await device.Open();
        Say("nach dem Neustart ohne Koppeln verbunden, die Folien sind noch da", await Until(() => computer.Peer is not null, 15) && !await Until(() => asked > 0, 1));
        await Picture("s6 Neustart");
        await station.Stop();
        await Picture("s7 Abriss");
    }

    /// Bluetooth am Android-Handy, im simulierten Funk des Emulators. Den Rechner spielt dort Pruefung.Android/funk.py an diesem Anschluss.
    static async Task ByRadio(Android phone, int port)
    {
        async Task<Wire> Open(CancellationToken ct)
        {
            var bridge = new TcpClient { NoDelay = true };
            await bridge.ConnectAsync(IPAddress.Loopback, port, ct);
            var stream = bridge.GetStream();
            async Task<byte[]> Read(int count)
            {
                var data = new byte[count];
                await stream.ReadExactlyAsync(data);
                return data;
            }
            async Task<int> Number() => BinaryPrimitives.ReadUInt16BigEndian(await Read(2));
            await Read(1);   // ist gleich zu Ende, wenn sich kein Handy bemerkbar macht
            var (packets, size) = (new Packets(), await Number());
            _ = Task.Run(async () =>
            {
                try { while (true) packets.Feed(await Read(await Number())); }
                catch (IOException) { }
                finally { packets.Close(); }
            });
            _ = packets.Pump(() => size, data =>
            {
                stream.Write([(byte)(data.Length >> 8), (byte)data.Length, .. data]);
                return true;
            }).ContinueWith(_ => bridge.Dispose());
            return packets.Open("Funk");
        }
        async IAsyncEnumerable<Nearby> Scan([EnumeratorCancellation] CancellationToken ct)
        {
            for (; ; await Task.Delay(200, ct)) yield return new("Funk", Open);
        }
        void Say(string what, bool ok, string detail = "") => Check($"Android über Bluetooth: {what}", ok, detail);

        var log = new ConcurrentQueue<string>();
        var desk = new Desk { Bluetooth = Scan };
        var station = new Station(desk, log.Enqueue, phone: IPAddress.Loopback);
        var computer = station.Computer;
        station.Start();
        var pictures = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "bilder")).FullName;
        await phone.Open(fresh: true);
        await phone.Allow(false);
        await phone.Wlan(false);
        await phone.Open();
        computer.Pair();
        await Until(() => computer.Code is not null);
        await phone.Scan(computer.Code!);
        await phone.Tap("While using the app");
        await phone.Until("Allow Folienheld to find");
        await phone.Picture(Path.Combine(pictures, "s6 Erlaubnis.png"));
        await phone.Tap("Allow");
        Say("beide Erlaubnisse gegeben, Code angenommen", await Until(() => computer.Asking is not null, 20));
        if (computer.Asking is not { } asking) { foreach (var line in log) Console.WriteLine($"  {line}"); return; }
        computer.Answer(asking, true);
        Say("verbunden", await Until(() => computer.PeerRoute == Route.Bluetooth, 10));

        var deck = desk.Office!.Open("Das Sonnensystem.pptx", @"C:\Schule\", Planets());
        ((FakeStarter)deck.SlideShowSettings).Run();
        await phone.Until("1 / 6");
        await phone.Tap("Weiter");
        Say("„Weiter“ kommt am Rechner an", await Until(() => station.Show.State.Slide == 2, 3));
        Say("Folien und Notizen kommen an", await phone.Until("Reihum", 15));

        await phone.Wlan(true);
        Say("wechselt von selbst ins WLAN", await Until(() => computer.PeerRoute == Route.Wlan, 20));
        var since = Stopwatch.GetTimestamp();
        await phone.Wlan(false);
        Say("und zurück, wenn es ausfällt", await Until(() => computer.PeerRoute == Route.Bluetooth, 20), $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s");

        await phone.Bluetooth(false);
        var lost = await Until(() => computer.Peer is null, 10);
        await phone.Tap("Zur Liste");
        Say("sagt, dass Bluetooth aus ist", await phone.Until("Läuft Folienheld am Rechner? Bluetooth ist an deinem Handy aus."));
        await phone.Picture(Path.Combine(pictures, "s7 Bluetooth aus.png"));
        await phone.Bluetooth(true);
        since = Stopwatch.GetTimestamp();
        Say("aus- und wieder eingeschaltet", lost && await Until(() => computer.PeerRoute == Route.Bluetooth, 20), $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s nach dem Einschalten");
        await phone.Picture(Path.Combine(pictures, "s7 Bluetooth.png"));

        await phone.Leave();
        Say("verabschiedet sich beim Verlassen", await Until(() => computer.Peer is null, 5) && log.Last(t => t.Contains("zu Ende")).Contains("Farewell"));
        await Task.Delay(3000);
        since = Stopwatch.GetTimestamp();
        await phone.Open();
        Say("nach der Rückkehr wieder verbunden", await Until(() => computer.PeerRoute == Route.Bluetooth, 15), $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s ab dem Öffnen");
        await station.Stop();
    }
}
