using System.Diagnostics;
using System.Runtime.InteropServices;
using Foundation;

namespace Folienheld;

/// Eine neue Version tritt an die Stelle der laufenden. Wie unter Windows startet sie dafür aus ihrem Zwischenordner und macht alles selbst, die alte
/// beendet sich nur. So lässt sich ein Fehler im Wechsel mit der nächsten Version beheben. Die Erlaubnisse bleiben: Mit derselben Kennung und
/// derselben Developer ID ist es für macOS dieselbe App.
static class Handover
{
    public const string Argument = "--ersetze", Failed = "--update-misslungen";
    const string Ready = "bereit";
    /// Nur, was wir selbst signiert haben. Die Prüfsumme liegt neben dem Paket: Wer das eine austauschen kann, kann auch das andere.
    const string Ours = "=anchor apple generic and certificate leaf[subject.OU] = \"W5SXNB95RM\"";

    /// In der alten. false: Die neue startet hier nicht. Dann ist nichts verändert.
    public static async Task<bool> Launch(string app)
    {
        if (Do("/usr/bin/codesign", "--verify", "--deep", "--strict", "-R", Ours, app) is not 0 and var code) throw new InvalidDataException($"Die Signatur stimmt nicht ({code}).");
        using var next = Process.Start(new ProcessStartInfo(NSBundle.FromPath(app)!.ExecutablePath!, [Argument, NSBundle.MainBundle.BundlePath, $"{Environment.ProcessId}"]) { RedirectStandardOutput = true })!;
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { while (await next.StandardOutput.ReadLineAsync(patience.Token) is { } line) if (line == Ready) return true; }
        catch (OperationCanceledException) { next.Kill(); }
        return false;
    }

    /// In der neuen: `target` ist die alte App, `before` ihr Prozess.
    public static void Run(string target, int before)
    {
        using var old = Process.GetProcessById(before);
        // Zuerst eine Kopie gleich daneben, denn tauschen lässt sich nur auf demselben Laufwerk. Ohne „.app“ am Ende hält macOS sie nicht für eine zweite App.
        // Mit der Nummer im Namen: Hat ein anderes Benutzerkonto die alte installiert, lässt sie sich am Ende nicht löschen und wäre dem nächsten Update im Weg.
        var spare = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileNameWithoutExtension(target)} {Updater.Mine.ToString(3)}");
        try
        {
            Remove();
            if (Do("/usr/bin/ditto", NSBundle.MainBundle.BundlePath, spare) != 0) return;   // etwa weil der Platz nicht reicht
            Directory.SetLastWriteTimeUtc(spare, DateTime.UtcNow);   // Nur an diesem Datum merkt macOS den Wechsel. Sonst zeigte es weiter das alte Symbol.
            Console.WriteLine(Ready);
            old.WaitForExit();
            if (!Swap())
            {
                Open(Failed, Marshal.GetLastPInvokeErrorMessage());
                return;
            }
            Rename();
            if (Open()) return;
            Swap();
            Open(Failed, "macOS öffnet die neue Version nicht.");
        }
        finally
        {
            try { Remove(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        // Beide wechseln in einem einzigen Schritt die Plätze. Es fehlt also nie eine, auch wenn der Strom ausfällt.
        bool Swap() => renamex_np(spare, target, 2) == 0;
        // Bis 0.4.0 hieß sie „Folienheld-Test“. Liegt daneben schon eine „Folienheld“, bleibt es dabei.
        void Rename()
        {
            var name = Path.Combine(Path.GetDirectoryName(target)!, "Folienheld.app");
            if (Path.GetFileName(target) == "Folienheld-Test.app" && renamex_np(target, name, 4) == 0) target = name;
        }
        bool Open(params string[] how) => Do("/usr/bin/open", ["-n", target, "--args", .. how]) == 0;
        void Remove() { if (Directory.Exists(spare)) Directory.Delete(spare, true); }
    }

    static int Do(string program, params string[] what)
    {
        using var process = Process.Start(program, what);
        process.WaitForExit();
        return process.ExitCode;
    }

    [DllImport("libc", SetLastError = true)] static extern int renamex_np(string from, string to, uint how);   // 2: beide tauschen, 4: nichts überschreiben
}
