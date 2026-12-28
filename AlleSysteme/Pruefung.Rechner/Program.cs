using System.Diagnostics;
using Folienheld.Pruefung;

Console.OutputEncoding = System.Text.Encoding.UTF8;   // Windows nähme sonst einen alten Zeichensatz
Environment.Exit(await Checks.Run(args));   // auch wenn noch ein Thread läuft
return 0;

namespace Folienheld.Pruefung
{
    /// Prüft die Apps am Rechner und am Handy. Ohne Angabe laufen alle Teile gleichzeitig, sonst nur die genannten.
    static partial class Checks
    {
        static readonly Lock printing = new();
        static readonly AsyncLocal<string> part = new();   // steht vor jeder Prüfung dieses Teils
        static int failed;

        public static async Task<int> Run(string[] only)
        {
            if (only is ["--simulator" or "--android" or "--funk", var with, ..])
            {
                await (only[0] == "--funk" ? ByRadio(new(with), int.Parse(only[2])) : OnDevice(only[0] == "--simulator" ? new IPhone(with) : new Android(with)));
                Console.WriteLine(failed == 0 ? "Alles in Ordnung." : $"{failed} Prüfungen fehlgeschlagen.");
                return failed;
            }
            Func<Task>[] parts = [Seats, Marks, Damaged, Control, Pairing, Remote, Pictures, Editing, Busy, Return, Slides, Updates, Replaced, Windows, Mac, RemoteMac, PicturesMac, EditingMac];
#if WINDOWS
            if (only is ["--powerpoint"]) return PlayPowerPoint();
            parts = [.. parts, Office, Point, Account, NoRadio];
#endif
            foreach (var name in only.Except(parts.Select(p => p.Method.Name))) Check(name, false, "diesen Teil gibt es nicht");   // sonst hieße es „in Ordnung“, ohne dass etwas lief
            var all = Task.WhenAll(parts.Where(p => only.Length == 0 || only.Contains(p.Method.Name)).Select(p => Task.Run(async () =>
            {
                try { await p(); }
                catch (Exception e) { Check(p.Method.Name, false, e.ToString()); }
            })));
            if (await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(50))) != all) Check("rechtzeitig fertig", false, "hängt");
            Console.WriteLine(failed == 0 ? "Alles in Ordnung." : $"{failed} Prüfungen fehlgeschlagen.");
            return failed == 0 ? 0 : 1;
        }

        static void Check(string what, bool ok, string detail = "")
        {
            lock (printing) Console.WriteLine($"{(ok ? "✓" : "✗")} {part.Value}{what}{(detail == "" ? "" : $" ({detail})")}");
            if (!ok) Interlocked.Increment(ref failed);
        }

        static void Equal<T>(string what, T actual, T expected) => Check(what, Equals(actual, expected), Equals(actual, expected) ? "" : $"ist {actual}, erwartet {expected}");

        /// Wartet, bis etwas eintritt. false: nicht rechtzeitig.
        static async Task<bool> Until(Func<bool> done, double seconds = 5)
        {
            var since = Stopwatch.GetTimestamp();
            while (!done() && Stopwatch.GetElapsedTime(since).TotalSeconds < seconds) await Task.Delay(5);
            return done();
        }

        /// Ein leerer Ordner. Nie der echte: Auf dem Mac liegen in „Application Support/Folienheld“ die Klassen der jetzigen App.
        static string Folder() => Directory.CreateTempSubdirectory("folienheld-pruefung-").FullName;
    }
}
