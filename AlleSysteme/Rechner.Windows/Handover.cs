using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Folienheld;

/// Eine neue Version tritt an die Stelle der laufenden. Sie startet dafür aus ihrem Zwischenordner und macht alles selbst, die alte beendet sich nur.
/// So lässt sich ein Fehler im Wechsel mit der nächsten Version beheben.
static class Handover
{
    public const string Argument = "--ersetze", Failed = "--update-misslungen";
    const string Ready = @"Local\Folienheld neue Version", Name = "Folienheld.exe";

    /// In der alten. false: Die neue startet hier nicht, etwa weil Windows sie sperrt. Dann ist nichts verändert.
    public static Task<bool> Launch(string folder) => Task.Run(() =>
    {
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Ready);
        try
        {
            using var next = Process.Start(Path.Combine(folder, Name), [Argument, AppContext.BaseDirectory, $"{Environment.ProcessId}"]);
            for (var i = 0; i < 300 && !next.HasExited; i++) if (ready.WaitOne(200)) return true;
            if (!next.HasExited) next.Kill();
        }
        catch (Win32Exception) { }
        return false;
    });

    /// In der neuen: `target` ist der Ordner der alten, `before` ihr Prozess.
    public static void Run(string target, int before)
    {
        // Windows beurteilt jede Datei einzeln. Fehlt am Ende eine, stünde der Benutzer ohne App da. Also alle probieren, solange die alte noch läuft.
        if (Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll").Any(part => !NativeLibrary.TryLoad(part, out _))) return;
        using var old = Process.GetProcessById(before);
        string[] how = [];
        using (new EventWaitHandle(false, EventResetMode.AutoReset, Program.Running))   // Ein ungeduldiger Doppelklick startet so keine zweite mitten im Tausch.
        {
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Ready)) ready.Set();
            old.WaitForExit();
            try { Updater.Replace(AppContext.BaseDirectory, target, Path.Combine(Updater.WorkIn(new WindowsDesktop().Folder), "alt")); }
            catch (Exception e) { how = [Failed, e.Message]; }
        }
        Process.Start(Path.Combine(target, Name), how).Dispose();
        // Sonst zeigen Verknüpfungen weiter das alte Symbol, und die Meldung für nur diese Datei reicht nicht. Zuletzt, denn sie wartet auf Windows.
        SHChangeNotify(0x08000000, 0x1000, 0, 0);
    }

    [DllImport("shell32")] static extern void SHChangeNotify(int what, uint how, nint item, nint other);
}
