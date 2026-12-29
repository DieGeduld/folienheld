using System.IO.Compression;
using System.Security.Cryptography;

namespace Folienheld;

/// Holt eine neue Version der App und übergibt an sie. Nur auf Knopfdruck: Von selbst redet Folienheld mit niemandem im Internet.
/// `launch` startet die neue aus ihrem Zwischenordner und sagt, ob sie wirklich läuft. Dann wartet sie nur noch darauf, dass sich diese hier beendet,
/// und setzt sich an deren Stelle. `source` nur für Prüfungen. `app`: am Mac der Pfad der App. Unter Windows null, dort ist sie ein Ordner voller Dateien.
public sealed class Updater(string folder, Func<string, Task<bool>> launch, string? source = null, string? app = null)
{
    /// Nicht über die Schnittstelle von GitHub: Dort sind 60 Abfragen je Stunde und Adresse erlaubt, und eine ganze Schule hat oft nur eine.
    const string GitHub = "https://github.com/DieGeduld/folienheld/releases/";
    static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(20) };

    readonly string source = source ?? GitHub, work = WorkIn(folder), name = app is null ? "Folienheld-Windows.zip" : "Folienheld-Mac.zip";
    string hash = "";

    public static Version Mine { get; } = typeof(Updater).Assembly.GetName().Version!;
    /// Der Zwischenordner. Nach dem Update verschwindet er wieder.
    public static string WorkIn(string folder) => Path.Combine(folder, "update");

    /// Eine neuere, die man jetzt holen kann
    public Version? Newer { get; private set; }
    public string Text { get; private set; } = $"Version {Mine.ToString(3)}";
    public bool Busy { get; private set; }
    public Action<string>? Log { get; set; }
    /// Kommt auf irgendeinem Thread.
    public event Action? Changed;

    public Task Search() => Work("Suche …", "GitHub ist nicht erreichbar. Hat dieser Rechner Internet?", async () =>
    {
        Newer = null;
        string[] lines;
        try { lines = (await web.GetStringAsync(source + "latest/download/version.txt")).Split('\n', StringSplitOptions.TrimEntries); }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { lines = [Mine.ToString(), ""]; }   // noch nichts veröffentlicht
        var latest = Version.Parse(lines[0]);
        // Die zweite Zeile gehört Windows, die dritte dem Mac. Ist sie leer, gibt es diese Version nur für das andere System.
        if (latest <= Mine || lines.ElementAtOrDefault(app is null ? 1 : 2) is not { Length: > 0 } sum) return $"Version {Mine.ToString(3)} ist die neueste.";
        (Newer, hash) = (latest, sum);
        return $"Version {latest} ist da.";
    });

    /// `showing`: Läuft gerade eine Show? Dann wird nur geladen, denn der Wechsel dauert ein paar Sekunden, in denen das Handy nichts steuern kann.
    public Task Install(Func<bool> showing, Action quit) => Work($"Version {Newer} wird geladen …", "Das hat nicht geklappt. Such noch einmal nach Updates.", async () =>
    {
        var (package, fresh) = (Path.Combine(work, name), Path.Combine(work, "neu"));
        try { File.Create(Path.Combine(app is null ? AppContext.BaseDirectory : Path.GetDirectoryName(app)!, "schreibprobe"), 1, FileOptions.DeleteOnClose).Dispose(); }
        catch (UnauthorizedAccessException) { return "In den Ordner von Folienheld lässt sich hier nichts schreiben. Lade die neue Version von Hand."; }
        catch (IOException) when (app is not null) { return "Zieh Folienheld zuerst in den Ordner „Programme“ und öffne es dort."; }   // Es läuft noch aus dem DMG.
        if (!Complete())
        {
            Clean();
            Directory.CreateDirectory(work);
            await Download($"{source}download/v{Newer}/{name}", package);
            if (!Complete()) throw new InvalidDataException("Die Prüfsumme stimmt nicht.");
        }
        if (showing()) return $"Version {Newer} ist geladen.";
        Say("Wird eingerichtet …");
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        ZipFile.ExtractToDirectory(package, fresh);
        if (!await launch(Directory.GetDirectories(fresh).Single()))
        {
            Log?.Invoke($"Update: Version {Newer} startet hier nicht.");
            Newer = null;
            return $"Die neue Version startet auf diesem Rechner nicht. Es bleibt bei {Mine.ToString(3)}.";
        }
        if (showing()) Say("Startet nach der Präsentation neu …");   // Sie hat gerade erst begonnen. Die neue Version wartet so lange.
        while (showing()) await Task.Delay(500);
        quit();
        return "Startet neu …";

        bool Complete()
        {
            if (!File.Exists(package)) return false;
            using var file = File.OpenRead(package);
            return Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.OrdinalIgnoreCase);
        }
    });

    /// Die neue Version kam nicht an die Stelle dieser hier, siehe `Replace`.
    public void Failed(string why)
    {
        Log?.Invoke($"Update misslungen: {why}");
        Say($"Das Update hat nicht geklappt. Es bleibt bei {Mine.ToString(3)}.");
    }

    /// Räumt weg, was vom letzten Update übrig ist. Klappt es nicht, dann beim nächsten Start.
    public void Clean()
    {
        try { if (Directory.Exists(work)) Patiently(() => Directory.Delete(work, true)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Nur für Windows. Läuft in der neuen Version: Ihre Dateien kommen an die Stelle der alten. Klappt es bei einer nicht, kommen alle alten zurück.
    /// Immer nur einzelne Dateien, nie der ganze Ordner: Manche packen die App mitten in ihre Downloads aus. Was die neue nicht mehr braucht, bleibt
    /// deshalb liegen; .NET lädt nur, was in Folienheld.deps.json steht.
    public static void Replace(string from, string to, string backup)
    {
        var names = Directory.GetFiles(from, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(from, f)).Order(StringComparer.Ordinal).ToArray();
        foreach (var name in names.Where(n => File.Exists(Path.Combine(to, n)))) Copy(name, to, backup);
        var touched = new List<string>();
        try
        {
            foreach (var name in names)
            {
                touched.Add(name);
                Copy(name, from, to);
            }
        }
        catch
        {
            foreach (var name in touched)
            {
                try
                {
                    if (File.Exists(Path.Combine(backup, name))) Copy(name, backup, to);
                    else Patiently(() => File.Delete(Path.Combine(to, name)));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // Die übrigen sollen trotzdem zurück.
            }
            throw;
        }

        // Nicht verschieben: Von einem Laufwerk zum anderen gelingt das unter Windows auch dann, wenn die alte Datei in Benutzung ist und liegen bleibt.
        static void Copy(string name, string from, string to)
        {
            var target = Path.Combine(to, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Patiently(() => File.Copy(Path.Combine(from, name), target, true));
        }
    }

    /// Kurz nach dem Ende eines Programms hält Windows seine Dateien noch fest, der Virenschutz sieht sie gerade durch, oder ein ungeduldiger Doppelklick
    /// hat die App noch einmal gestartet. Die endet dann gleich wieder. Höchstens 5 s.
    static void Patiently(Action action)
    {
        for (var left = 50; ; left--)
        {
            try { action(); return; }
            catch (Exception e) when (left > 0 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }

    async Task Download(string address, string file)
    {
        using var answer = (await web.GetAsync(address, HttpCompletionOption.ResponseHeadersRead)).EnsureSuccessStatusCode();
        await using var from = await answer.Content.ReadAsStreamAsync();
        await using var to = File.Create(file);
        using var patience = new CancellationTokenSource();
        var buffer = new byte[1 << 16];
        long got = 0;
        while (true)
        {
            patience.CancelAfter(TimeSpan.FromSeconds(30));   // so lange darf es stocken
            var count = await from.ReadAsync(buffer, patience.Token);
            if (count == 0) return;
            await to.WriteAsync(buffer.AsMemory(0, count));
            got += count;
            if (answer.Content.Headers.ContentLength is > 0 and { } all) Say($"Version {Newer} wird geladen … {100 * got / all} %");
        }
    }

    /// Eins nach dem anderen und nicht auf dem Thread der Oberfläche. `job` liefert den Text für danach, `trouble` steht dort, wenn etwas dazwischenkommt.
    async Task Work(string text, string trouble, Func<Task<string>> job)
    {
        if (Busy) return;
        Busy = true;
        Say(text);
        try { text = await Task.Run(job); }
        catch (Exception e)   // Was auch immer es war: Der Knopf soll wieder gehen.
        {
            Log?.Invoke($"Update: {e.GetType().Name} {e.Message}");
            (Newer, text) = (null, trouble);
        }
        Busy = false;
        Say(text);
    }

    void Say(string text)
    {
        if (text == Text && Busy) return;
        Text = text;
        Changed?.Invoke();
    }
}
