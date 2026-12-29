using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace Folienheld.Pruefung;

/// Das Update der App am Rechner, soweit es auf jedem System gleich ist. Den echten Wechsel von einer Version zur nächsten prüfen start.ps1 unter Windows
/// und mac-update.sh am Mac.
static partial class Checks
{
    /// Spielt die Veröffentlichungen bei GitHub.
    sealed class FakeGitHub : IDisposable
    {
        readonly HttpListener web = new();
        public string Address { get; }
        /// null: Es ist noch nichts veröffentlicht.
        public string? Newest;
        public byte[] Package = [];
        public string Hash = "", System = "Windows";
        public int Loads;

        public FakeGitHub(int port)
        {
            web.Prefixes.Add(Address = $"http://localhost:{port}/");
            web.Start();
            _ = Serve();
        }

        async Task Serve()
        {
            while (web.IsListening)
            {
                HttpListenerContext call;
                try { call = await web.GetContextAsync(); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                byte[]? answer = null;
                if (Newest is { } v && call.Request.Url!.AbsolutePath == "/latest/download/version.txt") answer = [.. (System == "Mac" ? $"{v}\nfür Windows\n{Hash}\n" : $"{v}\n{Hash}\n").Select(c => (byte)c)];
                if (call.Request.Url!.AbsolutePath == $"/download/v{Newest}/Folienheld-{System}.zip") (answer, Loads) = (Package, Loads + 1);
                if (answer is null) call.Response.StatusCode = 404;
                else await call.Response.OutputStream.WriteAsync(answer);
                call.Response.Close();
            }
        }

        public void Publish(string version, params (string Name, string Content)[] files)
        {
            using var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
                foreach (var (name, content) in files)
                {
                    using var entry = new StreamWriter(archive.CreateEntry(name).Open());
                    entry.Write(content);
                }
            (Newest, Package, Hash) = (version, zip.ToArray(), Convert.ToHexString(SHA256.HashData(zip.ToArray())));
        }

        public void Dispose() => web.Close();
    }

    static async Task Updates()
    {
        part.Value = "Update: ";
        var github = new FakeGitHub(47730);
        var folder = Folder();
        var (starts, showing, quits) = (true, false, 0);
        var launched = new List<string>();
        var updater = new Updater(folder, f =>
        {
            launched.Add(File.ReadAllText(Path.Combine(f, "Folienheld.exe")));
            showing = starts;   // Gerade da beginnt eine Show.
            return Task.FromResult(starts);
        }, github.Address);
        Task Install() => updater.Install(() => showing, () => quits++);

        await updater.Search();
        Check("noch nichts veröffentlicht", updater is { Newer: null, Busy: false, Text: var t } && t.EndsWith("ist die neueste."), updater.Text);
        github.Publish(Updater.Mine.ToString(3));
        await updater.Search();
        Check("schon die neueste", updater.Newer is null && updater.Text.EndsWith("ist die neueste."), updater.Text);
        github.Newest = "0.1.9";
        await updater.Search();
        Check("eine ältere zählt nicht", updater.Newer is null);
        github.Newest = "<html>Bitte im Schul-WLAN anmelden</html>";
        await updater.Search();
        Check("eine Anmeldeseite statt der Antwort", updater is { Newer: null, Busy: false } && updater.Text.StartsWith("GitHub ist nicht erreichbar"), updater.Text);

        github.Publish("99.0.0", ("Folienheld/Folienheld.exe", "neu"));
        await updater.Search();
        Check("gefunden", updater.Newer == new Version(99, 0, 0) && updater.Text == "Version 99.0.0 ist da.", updater.Text);
        var package = github.Package;
        github.Package = [.. package, 0];
        await Install();
        Check("beschädigt angekommen: startet nichts", launched.Count == 0 && quits == 0 && updater.Newer is null && updater.Text.StartsWith("Das hat nicht geklappt"), updater.Text);

        github.Package = package;
        await updater.Search();
        (github.Loads, showing) = (0, true);
        await Install();
        Check("während der Show nur geladen", launched.Count == 0 && quits == 0 && updater.Newer is not null && updater.Text == "Version 99.0.0 ist geladen.", updater.Text);
        (showing, starts) = (false, false);
        await Install();
        Check("die neue startet nicht: alles bleibt", launched is ["neu"] && quits == 0 && updater.Newer is null && updater.Text.Contains("Es bleibt bei"), updater.Text);
        starts = true;
        await updater.Search();
        var installing = Install();
        await Until(() => updater.Text.StartsWith("Startet nach"));
        await Task.Delay(700);
        Check("beginnt noch schnell eine Show, bleibt die alte bis zu ihrem Ende", quits == 0 && !installing.IsCompleted && updater.Text == "Startet nach der Präsentation neu …", updater.Text);
        showing = false;
        await installing;
        Check("eingerichtet, die alte beendet sich", launched is ["neu", "neu"] && quits == 1);
        Equal("dafür nur einmal geladen", github.Loads, 1);
        updater.Clean();
        Check("aufgeräumt", !Directory.Exists(Updater.WorkIn(folder)));

        // Der Mac hat ein eigenes Paket, und seine Prüfsumme steht in der dritten Zeile.
        Updater Mac(string app) => new(folder, f => Task.FromResult(File.Exists(Path.Combine(f, "Contents/Info.plist"))), github.Address, app);
        var mac = Mac(Path.Combine(folder, "Folienheld-Test.app"));
        github.Publish("99.0.0", ("Folienheld-Test.app/Contents/Info.plist", "neu"));
        await mac.Search();
        Check("Mac: eine Version nur für Windows zählt nicht", mac.Newer is null && mac.Text.EndsWith("ist die neueste."), mac.Text);
        github.System = "Mac";
        await mac.Search();
        await mac.Install(() => false, () => quits++);
        Check("Mac: lädt sein eigenes Paket und startet die App darin", quits == 2 && mac.Text == "Startet neu …", mac.Text);
        if (OperatingSystem.IsMacOS())   // Auf das Laufwerk des Systems lässt sich so wenig schreiben wie auf ein DMG.
        {
            mac = Mac("/Folienheld-Test.app");
            await mac.Search();
            await mac.Install(() => false, () => quits++);
            Check("Mac: noch nicht in „Programme“ gezogen", quits == 2 && mac.Newer is not null && mac.Text.StartsWith("Zieh Folienheld zuerst"), mac.Text);
        }

        github.Dispose();
        await updater.Search();
        Check("ohne Internet", updater is { Newer: null, Busy: false } && updater.Text.StartsWith("GitHub ist nicht erreichbar"), updater.Text);
    }

    static async Task Replaced()
    {
        part.Value = "Tausch: ";
        var (from, to, saved) = (Folder(), Folder(), Folder());
        void Put(string folder, string name, string text)
        {
            var file = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
        string All(string folder) => string.Join(" ", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => $"{Path.GetRelativePath(folder, f).Replace('\\', '/')}={File.ReadAllText(f)}").Order(StringComparer.Ordinal));
        foreach (var name in new[] { "a.dll", "de/b.dll", "z.exe" })
        {
            Put(from, name, "neu");
            Put(to, name, "alt");
        }
        Put(to, "Hausübung.docx", "bleibt");
        Put(from, "b.dll", "neu");   // gab es bisher nicht
        var before = All(to);

        Directory.CreateDirectory(Path.Combine(to, "m.dll", "im Weg"));   // An dieser Stelle geht es nicht weiter.
        Put(from, "m.dll", "neu");
        var failed = false;
        try { Updater.Replace(from, to, saved); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed = true; }
        Check("klappt eine Datei nicht, kommen alle alten zurück", failed && All(to) == before, All(to));

        Directory.Delete(Path.Combine(to, "m.dll"), true);
        var busy = File.Open(Path.Combine(to, "de/b.dll"), FileMode.Open, FileAccess.Read, FileShare.Read);   // Ein anderes Programm benutzt sie noch kurz.
        var replacing = Task.Run(() => Updater.Replace(from, to, saved));
        await Task.Delay(700);
        var waited = !replacing.IsCompleted;
        busy.Dispose();
        await replacing;
        Check("wartet auf eine Datei, die gerade benutzt wird", waited);
        Equal("alle neuen da, Fremdes unberührt", All(to), "Hausübung.docx=bleibt a.dll=neu b.dll=neu de/b.dll=neu m.dll=neu z.exe=neu");
    }
}
