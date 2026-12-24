using System.Net;
using Avalonia;
using Avalonia.Controls;

namespace Probe.Desktop;

static class Program
{
    /// Aufrufe für Tests: --rolle handy (spielt das Handy), --adresse 1.2.3.4 (getippte Adresse), --protokoll datei.txt,
    /// --vollbild 1 (Testfolie auf Bildschirm 1 im Vollbild; 0 ist der erste),
    /// --powerpoint (nur Windows: prüft das geöffnete PowerPoint ohne Klick, beendet es und dann sich selbst)
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        App.Desktop = () => Option("--rolle") == "handy"
            ? new Window { Title = "Folienheld-Probe – Handy", Width = 390, Height = 760, Content = new PhoneView() }
            : new PcWindow(new Log(Option("--protokoll")),
                IPAddress.TryParse(Option("--adresse"), out var ip) ? ip : null, int.TryParse(Option("--vollbild"), out var screen) ? screen : null,
                args.Contains("--powerpoint"));
        try { AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args); }
        catch (Exception e) { new Log(Option("--protokoll")).Add($"Absturz: {e}"); throw; }
    }
}
