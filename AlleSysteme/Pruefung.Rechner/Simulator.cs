using System.Diagnostics;
using System.Net;

namespace Folienheld.Pruefung;

static partial class Checks
{
    /// Die echte App im iPhone-Simulator gegen die echte App am Rechner, mit nachgebautem PowerPoint. handy.sh hat sie vorher gebaut und installiert.
    /// Tippen kann man dort nicht, das prüft `UsePhone`. Hier geht es um das, was nur iOS anders macht. Bilder landen im Ordner „bilder“.
    static async Task Simulator(string device)
    {
        const string app = "at.folienheld.pruefung";
        var output = AppContext.BaseDirectory;
        Directory.CreateDirectory(Path.Combine(output, "bilder"));
        async Task<string> Sim(params string[] what)
        {
            using var p = Process.Start(new ProcessStartInfo("xcrun", ["simctl", .. what]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var (text, trouble) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            await p.WaitForExitAsync();
            if (p.ExitCode != 0 && what[0] != "terminate") Check($"simctl {what[0]}", false, await trouble);   // beenden darf man auch, was nicht läuft
            return await text;
        }
        Task<string> Open(params string[] with) => Sim(["launch", $"--stdout={output}handy.txt", $"--stderr={output}handy-fehler.txt", device, app, .. with]);
        async Task Picture(string name)
        {
            await Task.Delay(700);   // bis sich nichts mehr bewegt
            await Sim("io", device, "screenshot", Path.Combine(output, "bilder", $"{name}.png"));
        }

        await Sim("ui", device, "appearance", "light");
        await Sim("status_bar", device, "override", "--time", "09:41", "--batteryState", "charged", "--batteryLevel", "100");
        var desk = new Desk();
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var station = new Station(desk, log.Enqueue, phone: IPAddress.Loopback);
        var asked = 0;
        station.Computer.Received += m => { if (m is NeedImages) asked++; };
        station.Start();
        var computer = station.Computer;
        await Open("frisch");
        await Task.Delay(5000);   // nur die Testfassung im Simulator startet so langsam
        await Picture("s1 Start");
        computer.Pair();
        await Until(() => computer.Code is not null);
        await Sim("terminate", device, app);
        await Open($"code={computer.Code}");
        Check("Simulator: Code angenommen", await Until(() => computer.Asking is not null, 15));
        await Picture("s2 Zahl");
        computer.Answer(computer.Asking!, true);
        Check("Simulator: verbunden", await Until(() => computer.Peer is not null));
        var deck = desk.Office!.Open("Das Sonnensystem.pptx", @"C:\Schule\", Planets());
        Check("Simulator: bittet um die Folien", await Until(() => asked > 0));
        await Picture("s3 Bereit");
        ((FakeStarter)deck.SlideShowSettings).Run();
        ((FakeView)desk.Office.Shows[0].View).GotoSlide(2);
        await Until(() => station.Show.State.Slide == 2);
        await Picture("s4 Show");
        station.Book.Put(new Demo().Classes.Plans[0]);
        await Sim("ui", device, "appearance", "dark");
        await Picture("s5 dunkel");
        await Sim("ui", device, "appearance", "light");

        // Eine andere App nach vorn und wieder zurück
        await Sim("launch", device, "com.apple.Preferences");   // braucht im Simulator ein paar Sekunden
        Check("Simulator: verabschiedet sich beim Verlassen", await Until(() => log.Any(t => t.Contains("zu Ende")), 15) && log.Last(t => t.Contains("zu Ende")).Contains("Farewell"));
        await Task.Delay(3000);
        var since = Stopwatch.GetTimestamp();
        var pid = (await Open()).Split(' ')[^1].Trim();
        Check("Simulator: nach der Rückkehr wieder verbunden", await Until(() => computer.Peer is not null, 8), $"{Stopwatch.GetElapsedTime(since).TotalSeconds:0.0} s ab dem Öffnen");

        // Verbrauch, wenn niemand etwas tut
        var before = Processor(pid);
        await Task.Delay(8000);
        Check("Simulator: braucht in Ruhe kaum Rechenzeit", Processor(pid) - before < 0.4, $"{Processor(pid) - before:0.00} s in 8 s");

        await Sim("terminate", device, app);
        await Until(() => computer.Peer is null, 6);
        asked = 0;
        await Open();
        Check("Simulator: nach dem Neustart ohne Koppeln verbunden, die Folien sind noch da", await Until(() => computer.Peer is not null, 15) && !await Until(() => asked > 0, 1));
        await Picture("s6 Neustart");
        await station.Stop();
        await Picture("s7 Abriss");
        await Sim("status_bar", device, "clear");

        static double Processor(string pid)
        {
            using var p = Process.Start(new ProcessStartInfo("ps", ["-o", "time=", "-p", pid]) { RedirectStandardOutput = true })!;
            var parts = p.StandardOutput.ReadToEnd().Trim().Split(':');
            return parts.Length < 2 ? double.NaN : int.Parse(parts[^2]) * 60 + double.Parse(parts[^1], System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
