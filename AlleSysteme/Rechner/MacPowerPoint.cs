using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Folienheld;

/// Was davon nur der Mac selbst kann, siehe Rechner.Mac. Die Prüfungen bilden es nach.
public interface IMacOffice
{
    /// Führt einen Befehl aus powerpoint.applescript aus. null: PowerPoint läuft nicht. Lehnt es ihn ab, kommt ein `ScriptException`.
    string? Script(params string[] command);
    /// Tippt eine Foliennummer in die laufende Show. false: Das hat der Benutzer nicht erlaubt.
    bool Type(int position);
    /// Eine Seite als JPEG
    byte[] Page(string pdf, int number, int width, int height);
    /// Während der Show soll der Bildschirm anbleiben.
    bool Awake { set; }
}

public sealed class ScriptException(int number, string message) : Exception(message)
{
    public int Number => number;
}

/// Fenster der laufenden Show, gemessen von der linken oberen Ecke des Hauptbildschirms
public sealed record Stage(double Left, double Top, double Right, double Bottom);

/// Steuert das laufende PowerPoint am Mac über AppleScript, wie die jetzige Mac-App. Zwei Dinge gehen dort schlechter als unter Windows: Es
/// verrät nicht, bei welchem Klick eine Folie steht, und gibt Folienbilder nur alle auf einmal her, als PDF. Das dauert Sekunden, in denen es
/// nichts anderes annimmt. `outbox`: Ordner, in den PowerPoint ohne Nachfrage schreiben darf. `cache` darf das System jederzeit leeren.
public sealed class MacPowerPoint(IMacOffice mac, string outbox, string cache) : IPowerPoint
{
    const string Forbidden = "Folienheld darf PowerPoint nicht steuern. Erlaube es am Mac in den Systemeinstellungen unter „Datenschutz & Sicherheit“, „Automation“.";
    const string Closed = "PowerPoint läuft nicht.";
    /// So lange wartet ein Blick auf den Stand, wenn PowerPoint noch mit etwas anderem beschäftigt ist.
    static readonly TimeSpan Glancing = TimeSpan.FromSeconds(0.5);

    /// Eine Präsentation, wie sie beim Lesen war. `Pdf` enthält ihre Folienbilder, sobald sie einmal ausgegeben ist. Ausgeblendete Folien fehlen
    /// darin, `Pages` nennt zu jeder Seite die Nummer in der Datei.
    sealed record Content(string File, int[] Clicks, int[] Pages, string Pdf);

    readonly Worker worker = new();
    volatile bool printing;
    volatile Stage? stage;

    // Das Weitere nur auf dem Thread von `worker`
    readonly Dictionary<string, string> opened = [];
    Glance last = new(Phase.NoPowerPoint);
    Content? content, printed, refused;   // zuletzt gelesen, zuletzt ausgegeben, Ausgabe gescheitert
    Message? done;                        // Befehl seit dem letzten Blick
    int jump;                             // dorthin geht ein direkter Sprung, bis er angekommen ist

    /// null: Es läuft keine Show.
    public Stage? Stage => stage;

    public Task<Glance> Look() => Do(() =>
    {
        try { last = Parse(mac.Script("state")?.Split('\t')); }
        catch (ScriptException e) when (e.Number is -600 or -609) { last = new(Phase.NoPowerPoint); }   // beendet sich gerade
        catch (ScriptException e) when (e.Number == -1743) { last = new(Phase.NoPresentation, Blocked: Forbidden); }
        done = null;
        if (last.Phase != Phase.Showing) stage = null;
        mac.Awake = last.Phase == Phase.Showing;
        return last;
    }, Glancing);

    Glance Parse(string[]? answer)
    {
        if (answer is not [var phase, var number, var count, var title, var file, var state, var bounds, .. var open])
        {
            opened.Clear();
            return new(answer is null ? Phase.NoPowerPoint : Phase.NoPresentation);
        }
        foreach (var closed in opened.Keys.Except(open).ToArray()) opened.Remove(closed);
        var total = Whole(count);
        if (phase == "editing") return new(Phase.Editing, title, file, Saved(title, file), total, Open: open);

        if (bounds.Split(' ') is [var left, var top, var right, var bottom]) stage = new(Whole(left), Whole(top), Whole(right), Whole(bottom));
        var position = state == "done" ? total : Math.Clamp(Whole(number), 1, total);
        var clicks = content?.File == file ? content.Clicks.ElementAtOrDefault(position - 1) : 0;
        return new(Phase.Showing, title, file, null, total, position, Click(position, clicks), clicks, state == "black", Open: open);
    }

    /// Bei welchem Klick die Folie steht, mitgezählt: Vorwärts beginnt eine Folie am Anfang, rückwärts am Ende. Klicks am Mac selbst sieht das nicht.
    int Click(int position, int clicks)
    {
        if (position == jump)
        {
            jump = 0;
            return 0;
        }
        if (position != last.Position) return position > last.Position ? 0 : clicks;
        return done switch
        {
            Next => Math.Min(last.Step + 1, clicks),
            Previous => Math.Max(last.Step - 1, 0),
            _ => Math.Min(last.Step, clicks)
        };
    }

    /// Wann die Datei zuletzt gespeichert wurde. Liegt sie in der Cloud oder ist sie noch nie gespeichert, verrät das am Mac niemand. Dann zählt,
    /// seit wann sie offen ist: Neue Bilder gibt es erst, wenn man sie wieder öffnet.
    string Saved(string title, string file)
    {
        if (File.Exists(file)) return File.GetLastWriteTimeUtc(file).ToString("O", CultureInfo.InvariantCulture);
        if (!opened.TryGetValue(title, out var since)) opened[title] = since = Guid.NewGuid().ToString();
        return since;
    }

    public Task Perform(Message command, TimeSpan patience) => Do(() =>
    {
        jump = 0;
        switch (command)
        {
            case Choose choice: Ask("choose", choice.Presentation); break;
            case StartShow: Ask("start"); break;
            case EndShow: Ask("stop"); break;
            case Next: Ask("next"); break;
            case Previous: Ask("previous"); break;
            case Black black: Ask(black.On ? "black" : "unblack"); break;
            case GoTo to:
                Ask("check");   // Ohne laufende Show landeten die Ziffern im Text der Folie.
                if (mac.Type(to.Slide)) jump = to.Slide;
                else Ask("goto", $"{to.Slide}");
                break;
        }
        done = command;
        return true;
    }, patience);

    /// Ungespeicherte Änderungen meldet es nie: Schon das Starten der Show gilt als eine, und dann käme jedes Mal alles neu ans Handy.
    public Task<(Slides Slides, double Aspect, string Saved, bool Changed)> Read(string file) => Do(() =>
    {
        var lines = Ask("slides", file).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ')).ToArray();
        bool[] hidden = [.. lines[1..].Select(l => l[0] == "true")];
        var saved = Saved(last.Title, file);
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{file}|{saved}|{string.Join(' ', hidden)}")))[..16];
        content = new(file, [.. lines[1..].Select(l => Math.Max(0, Whole(l[1])))], [.. Enumerable.Range(1, hidden.Length).Where(p => !hidden[p - 1])], Path.Combine(cache, $"{name}.pdf"));
        // Der Zusatz sorgt dafür, dass es nach der Show die neuen Bilder gibt.
        return (new Slides(hidden), (double)Whole(lines[0][0]) / Whole(lines[0][1]), Printed(content) is { } used && used != content ? saved + " mit vorigen Bildern" : saved, false);
    });

    public Task<string> Notes(string file, int position) => Do(() => PowerPoint.Lines(Ask("notes", file, $"{position}")));

    public async Task<byte[]> Picture(string file, int position, int width, double aspect)
    {
        var all = await Do(() => Print(file));
        return await Task.Run(() => mac.Page(all.Pdf, Array.IndexOf(all.Pages, position) + 1, width, (int)Math.Round(width / aspect)));
    }

    public Task Prepare(string file) => Do(() => Print(file));

    /// Die Fassung, deren Bilder jetzt gelten, wenn sie schon ausgegeben ist. In der Show genügt die vorige: Wer noch schnell speichert und dann
    /// startet, soll nicht warten.
    Content? Printed(Content now)
    {
        if (File.Exists(now.Pdf)) return now;
        return last.Phase == Phase.Showing && printed is { } old && old.File == now.File && old.Clicks.Length == now.Clicks.Length && now.Pages.All(old.Pages.Contains) && File.Exists(old.Pdf) ? old : null;
    }

    Content Print(string file)
    {
        if (content is not { } now || now.File != file) throw new InvalidOperationException("Die Präsentation ist nicht mehr dran.");
        if (Printed(now) is { } ready) return printed = ready;
        if (now == refused) throw new InvalidOperationException("PowerPoint hat die Folienbilder nicht ausgegeben.");
        Directory.CreateDirectory(outbox);
        Directory.CreateDirectory(cache);
        foreach (var rest in Directory.GetFiles(outbox)) File.Delete(rest);   // nach einem Absturz mittendrin
        var fresh = Path.Combine(outbox, Path.GetFileName(now.Pdf));
        printing = true;
        try
        {
            Ask("export", file, fresh);
            File.Move(fresh, now.Pdf);
        }
        catch (Exception e) when (e is not ScriptException { Number: -1712 })
        {
            refused = now;   // Sonst hielte jedes einzelne Bild PowerPoint von Neuem sekundenlang auf.
            throw;
        }
        finally
        {
            printing = false;
            File.Delete(fresh);
        }
        foreach (var old in new DirectoryInfo(cache).GetFiles("*.pdf").OrderByDescending(f => f.LastWriteTimeUtc).Skip(5)) old.Delete();
        return printed = now;
    }

    string Ask(params string[] command) => mac.Script(command) ?? throw new InvalidOperationException(Closed);

    static int Whole(string number) => int.Parse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    /// Ist PowerPoint nach `patience` noch mit etwas anderem beschäftigt, geschieht `action` gar nicht mehr. Ohne Angabe wartet es, solange es dauert.
    async Task<T> Do<T>(Func<T> action, TimeSpan? patience = null)
    {
        var taken = 0;   // wer zuerst kommt: der Thread, der es ausführt, oder das Ende der Geduld
        var result = worker.Run(() =>
        {
            if (Interlocked.Exchange(ref taken, 1) != 0) return default!;
            try { return action(); }
            catch (ScriptException e)
            {
                throw e.Number switch
                {
                    -1712 => new TimeoutException(PowerPoint.Dialog, e),
                    -600 or -609 => new InvalidOperationException(Closed, e),
                    -1743 => new InvalidOperationException(Forbidden, e),
                    >= 1000 and < 1100 => new InvalidOperationException(e.Message, e),   // der Text steht so im Skript
                    _ => e
                };
            }
        });
        if (patience is { } p && await Task.WhenAny(result, Task.Delay(p)) != result && Interlocked.Exchange(ref taken, 1) == 0)
            throw new TimeoutException(printing ? "Einen Moment, PowerPoint bereitet noch die Folienbilder vor." : PowerPoint.Dialog);
        return await result;
    }
}
