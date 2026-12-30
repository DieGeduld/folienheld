using System.Net;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;

namespace Folienheld;

/// Was jedes System anders macht. Es steht in Rechner.Windows und Rechner.Mac, die Prüfungen bilden es nach.
public interface IDesktop
{
    /// So heißt der Rechner am Handy.
    string Name { get; }
    /// Ordner nur für diese App: Klassen, Einstellungen, Kopplungen
    string Folder { get; }
    IPowerPoint PowerPoint { get; }
    /// Holt die laufende Show nach vorn. Startet sie ein anderes Programm, bleibt sie sonst hinter dem, was gerade offen ist.
    void ShowToFront();
    /// Laserpunkt über der laufenden Show: 0…1 auf der Folie, Ursprung oben links. Bleibt der nächste 1 s aus, verschwindet er von selbst.
    void Laser(double x, double y, double aspect, string color, double size);
    void LaserOff();
    /// Verschlüsselt, was nur dieses Benutzerkonto lesen darf.
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
    /// Lässt es sich nicht ändern, etwa auf einem verwalteten Schul-PC, bleibt es, wie es war.
    bool StartsAtLogin { get; set; }
    /// Steht die App nur neben der Uhr, ohne Knopf in der Taskleiste? Am Mac steht sie in der Menüleiste.
    bool InTray => true;
    /// Zeigt das Symbol der App. Nur der Mac braucht ein eigenes: Das von Avalonia meldet dort keine Klicks und verrät nicht, wo es steht.
    /// `away`: Jemand klickt woandershin. Zurück kommt, womit sich der Hinweistext am Symbol ändern lässt.
    Action<string>? ShowIcon(Action click, Action away) => null;
    /// Rückt ein Fenster an das Symbol: gleich über die Uhr, am Mac darunter. Die Leiste von Windows kann auch oben oder an der Seite liegen.
    void Place(Window window)
    {
        if (window.Screens.Primary is not { } screen) return;
        window.MaxHeight = screen.WorkingArea.Height / screen.Scaling - 24;
        var size = PixelSize.FromSize(window.FrameSize ?? window.ClientSize, screen.Scaling);
        window.Position = screen.WorkingArea.BottomRight - new PixelPoint(size.Width, size.Height) - PixelPoint.FromPoint(new(12, 12), screen.Scaling);
    }
    /// Ist dieses Fenster vor allen anderen Programmen? Unter Windows genügt `IsActive` nicht: Das gilt auch dann, wenn es gar nicht nach vorn durfte.
    bool InFront(Window window) => window.IsActive;
    /// Was mit einer Erlaubnis des Benutzers besser ginge, und der Weg dorthin. null: nichts, oder er hat es schon erlaubt.
    (string Text, Action Allow)? Wish => null;
    /// null: Hier kann sich die App nicht selbst aktualisieren.
    Updater? Updates => null;
    /// Siehe `Computer.Bluetooth`. null: Hier gibt es keins.
    Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth { get; }
    /// Nur, wenn es sicher ausgeschaltet ist. Hat der Rechner keins oder fehlt die Erlaubnis, hülfe Einschalten nicht. Die Oberfläche fragt jede Sekunde.
    bool BluetoothOff => false;
}

/// `LaserColor` ist ein Name aus `Colors`, `LaserSize` ein Vielfaches der üblichen Größe. `KnowsTray`: Der Hinweis nach dem ersten Schließen kam schon.
public sealed record Settings(string LaserColor = "Rot", double LaserSize = 1, bool KnowsTray = false)
{
    public static readonly (string Name, string Code)[] Colors = [("Rot", "#FF0000"), ("Grün", "#00D84A"), ("Blau", "#1E6BFF"), ("Gelb", "#FFD60A"), ("Magenta", "#FF2DAA")];

    internal string LaserCode => Colors.FirstOrDefault(c => c.Name == LaserColor, Colors[0]).Code;
}

/// Alles, was am Rechner läuft, ohne die Fenster: Verbindung zum Handy, PowerPoint und Klassen.
public sealed class Station
{
    readonly IDesktop desktop;
    readonly CancellationTokenSource running = new();
    readonly string settingsFile;
    Task work = Task.CompletedTask;

    public Computer Computer { get; }
    public Show Show { get; }
    public Book Book { get; }

    /// Etwas ist neu, das ein Fenster zeigen könnte. Kommt auf irgendeinem Thread.
    public event Action? Changed;

    public Station(IDesktop desktop, Action<string>? log = null, int port = Phone.Port, IPAddress? phone = null)
    {
        this.desktop = desktop;
        Directory.CreateDirectory(desktop.Folder);
        settingsFile = Path.Combine(desktop.Folder, "einstellungen.json");
        Settings = Load(settingsFile, d => JsonSerializer.Deserialize(d, BookJson.Default.Settings)) ?? new();
        Book = new(desktop.Folder);
        var pairings = Path.Combine(desktop.Folder, "kopplungen");
        Computer = new(desktop.Name, Load(pairings, desktop.Unprotect), d => Files.Write(pairings, desktop.Protect(d)), port) { Bluetooth = desktop.Bluetooth, Typed = phone, Log = log };
        Show = new(Computer, desktop.PowerPoint, Book, desktop, () => Settings) { Log = log };
        Computer.Changed += () => Changed?.Invoke();
        Show.Changed += () => Changed?.Invoke();
        Book.Changed += () => Changed?.Invoke();
        if (desktop.Updates is { } updates)
        {
            updates.Log = log;
            updates.Changed += () => Changed?.Invoke();
        }

        T? Load<T>(string file, Func<byte[], T?> read) where T : class
        {
            try { return File.Exists(file) ? read(File.ReadAllBytes(file)) : null; }
            catch (Exception e)   // Dann gelten die üblichen Einstellungen, oder man koppelt neu.
            {
                log?.Invoke($"{Path.GetFileName(file)} nicht lesbar: {e.Message}");
                return null;
            }
        }
    }

    public Settings Settings
    {
        get;
        set
        {
            field = value;
            if (Show is null) return;   // eben erst gelesen
            try { Files.Write(settingsFile, JsonSerializer.SerializeToUtf8Bytes(value, BookJson.Default.Settings)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Computer.Log?.Invoke($"Einstellungen nicht gespeichert: {e.Message}"); }   // dann gelten sie nur bis zum Beenden
        }
    }

    public bool StartsAtLogin { get => desktop.StartsAtLogin; set => desktop.StartsAtLogin = value; }
    public bool InTray => desktop.InTray;
    public (string Text, Action Allow)? Wish => desktop.Wish;
    public Updater? Updates => desktop.Updates;
    public bool BluetoothOff => desktop.BluetoothOff;
    public Action<string>? ShowIcon(Action click, Action away) => desktop.ShowIcon(click, away);
    public void Place(Window window) => desktop.Place(window);
    public bool InFront(Window window) => desktop.InFront(window);

    public void Start() => work = Task.WhenAll(Computer.Run(running.Token), Show.Run(running.Token));

    /// Verabschiedet sich vom Handy, sonst merkte es das erst nach 4 s.
    public async Task Stop()
    {
        Computer.StopPairing();
        await running.CancelAsync();
        await Task.WhenAny(work, Task.Delay(1500));
    }
}
