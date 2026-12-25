using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Folienheld;

/// Sitzpläne und Mitarbeit. Sie liegen nur auf diesem Rechner, das Handy bekommt eine Kopie.
/// Die Datei hat denselben Aufbau wie bei der jetzigen Mac-App, sie lässt sich also hinüberkopieren.
public sealed class Book
{
    /// `Log`: Plan, dann Tag (2026-12-31), dann Name, dann Anzahl
    internal sealed record Store(SeatingPlan[] Plans, Dictionary<string, Dictionary<string, Dictionary<string, int>>> Log);

    const string NotSaved = "Die letzte Änderung an deinen Klassen ließ sich nicht speichern:";
    readonly Lock gate = new();
    readonly string file;
    readonly bool readable = true;
    Store store = new([], []);

    /// Bei jeder Änderung, auf dem Thread, der sie gemacht hat
    public event Action? Changed;
    /// Was beim Lesen oder Speichern nicht geklappt hat, für den Benutzer
    public string? Trouble { get; private set; }

    public Book(string folder)
    {
        file = Path.Combine(folder, "klassen.json");
        try
        {
            if (!File.Exists(file)) return;
            var read = JsonSerializer.Deserialize(File.ReadAllBytes(file), BookJson.Default.Store) ?? throw new JsonException();
            if (read.Plans.Any(p => p.Rows < 1 || p.Cols < 1 || p.Seats.Length != p.Rows * p.Cols)) throw new JsonException();
            store = read;
        }
        catch (JsonException)
        {
            // Beiseitelegen statt überschreiben, denn vielleicht lässt sich noch etwas retten.
            var aside = Path.Combine(folder, $"klassen unlesbar {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.json");
            File.Move(file, aside);
            Trouble = $"Die Datei mit deinen Klassen war beschädigt. Sie liegt jetzt unverändert hier: {aside}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            readable = false;   // Sie ist noch da. Leer weiterzumachen und zu speichern, löschte alles.
            Trouble = $"Deine Klassen lassen sich gerade nicht lesen: {e.Message} Beende Folienheld und starte es neu. Bis dahin wird nichts gespeichert.";
        }
    }

    public IReadOnlyList<SeatingPlan> Plans { get { lock (gate) return store.Plans; } }

    public static string Today => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// Alles, was das Handy braucht
    public Classes Classes
    {
        get
        {
            lock (gate) return new(store.Plans, store.Log.Where(l => l.Value.ContainsKey(Today)).ToDictionary(l => l.Key, l => new Dictionary<string, int>(l.Value[Today])));
        }
    }

    /// Anzahl der Tage mit Einträgen
    public int Lessons(string plan) { lock (gate) return store.Log.TryGetValue(plan, out var days) ? days.Count(d => d.Value.Count > 0) : 0; }

    // ponytail: Einträge hängen am Namen. Wer umbenannt wird, beginnt neu; die alten Einträge bleiben im Export.
    public void Mark(Mark mark)
    {
        lock (gate)
        {
            if (!store.Plans.Any(p => p.Id == mark.Plan && p.Seats.Contains(mark.Student)) || mark.Student == "") return;
            if (!store.Log.TryGetValue(mark.Plan, out var days)) store.Log[mark.Plan] = days = [];
            if (!days.TryGetValue(Today, out var today)) days[Today] = today = [];
            var count = today.GetValueOrDefault(mark.Student) + Math.Sign(mark.Delta);
            if (count > 0) today[mark.Student] = count;
            else today.Remove(mark.Student);
            Save();
        }
        Changed?.Invoke();
    }

    /// Fügt den Plan hinzu oder ersetzt den mit derselben `Id`.
    public void Put(SeatingPlan plan)
    {
        lock (gate)
        {
            var i = Array.FindIndex(store.Plans, p => p.Id == plan.Id);
            store = store with { Plans = i < 0 ? [.. store.Plans, plan] : [.. store.Plans[..i], plan, .. store.Plans[(i + 1)..]] };
            Save();
        }
        Changed?.Invoke();
    }

    /// Löscht den Plan und alle Einträge dazu.
    public void Delete(string plan)
    {
        lock (gate)
        {
            store = store with { Plans = [.. store.Plans.Where(p => p.Id != plan)] };
            store.Log.Remove(plan);
            Save();
        }
        Changed?.Invoke();
    }

    /// Tabelle für Excel mit Strichpunkten: eine Zeile je Schüler, eine Spalte je Tag. Wer nicht mehr im Plan sitzt, aber Einträge hat, kommt ans Ende.
    public string Export(string plan)
    {
        lock (gate)
        {
            var log = store.Log.GetValueOrDefault(plan) ?? [];
            var days = log.Where(d => d.Value.Count > 0).Select(d => d.Key).Order(StringComparer.Ordinal).ToArray();
            var seated = store.Plans.First(p => p.Id == plan).Students();
            var names = seated.Concat(log.Values.SelectMany(d => d.Keys).Distinct().Except(seated).Order(StringComparer.CurrentCulture));
            static string Cell(string s) => s.AsSpan().ContainsAny(";\"\r\n") ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
            var lines = names.Select(n => string.Join(';', days.Select(d => Symbol(log[d].GetValueOrDefault(n))).Prepend(Cell(n))));
            return "\uFEFF" + string.Join("\r\n", lines.Prepend(string.Join(';', days.Prepend("Name")))) + "\r\n";   // ohne das Zeichen vorn zeigte Excel Umlaute falsch
        }
    }

    /// ~ nach einer Meldung, + ab zwei, ++ ab drei am selben Tag
    public static string Symbol(int count) => count switch { < 1 => "", 1 => "~", 2 => "+", _ => "++" };

    void Save()
    {
        if (!readable) return;
        try
        {
            Files.Write(file, JsonSerializer.SerializeToUtf8Bytes(store, BookJson.Default.Store));
            if (Trouble?.StartsWith(NotSaved) == true) Trouble = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trouble = $"{NotSaved} {e.Message}"; }
    }
}

public static class Seating
{
    public const int Most = 15;   // Reihen, und Plätze je Reihe

    public static SeatingPlan New(string name) => new(Guid.NewGuid().ToString().ToUpperInvariant(), name, 5, 6, [.. Enumerable.Repeat("", 30)]);

    public static string[] Students(this SeatingPlan plan) => [.. plan.Seats.Where(s => s != "").Distinct()];

    /// Andere Größe, aber nie so klein, dass ein Name verloren ginge
    public static SeatingPlan Resize(this SeatingPlan plan, int rows, int cols)
    {
        var needed = plan.Needed();
        (rows, cols) = (Math.Max(rows, needed.Rows), Math.Max(cols, needed.Cols));
        return plan with { Rows = rows, Cols = cols, Seats = [.. from r in Enumerable.Range(0, rows) from c in Enumerable.Range(0, cols) select r < plan.Rows && c < plan.Cols ? plan.Seats[r * plan.Cols + c] : ""] };
    }

    /// Kleiner lässt sich der Plan nicht machen, ohne Namen zu verlieren.
    public static (int Rows, int Cols) Needed(this SeatingPlan plan)
    {
        var taken = Enumerable.Range(0, plan.Seats.Length).Where(i => plan.Seats[i] != "").DefaultIfEmpty(0).ToArray();
        return (taken.Max(i => i / plan.Cols) + 1, taken.Max(i => i % plan.Cols) + 1);
    }

    /// Aus einer Tabelle, gespeichert als CSV: Jede Zelle ist ein Platz, so wie er dort steht. Excel speichert je nach Auswahl in UTF-8 oder
    /// im alten Zeichensatz von Windows. `lost`: So viele Namen haben in einem Plan dieser Größe keinen Platz.
    public static SeatingPlan FromCsv(string name, byte[] data, out int lost)
    {
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(data).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { text = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(data); }
        var rows = Cells(text, text.Contains(';') ? ';' : text.Contains('\t') ? '\t' : ',');
        while (rows is [.., var last] && last.All(c => c == "")) rows.RemoveAt(rows.Count - 1);
        int height = Math.Clamp(rows.Count, 1, Most), width = Math.Clamp(rows.Select(r => r.FindLastIndex(c => c != "") + 1).DefaultIfEmpty(0).Max(), 1, Most);
        string[] seats = [.. from r in Enumerable.Range(0, height) from c in Enumerable.Range(0, width) select rows.ElementAtOrDefault(r)?.ElementAtOrDefault(c) ?? ""];
        lost = rows.Sum(r => r.Count(c => c != "")) - seats.Count(s => s != "");
        return New(name) with { Rows = height, Cols = width, Seats = seats };
    }

    static List<List<string>> Cells(string text, char separator)
    {
        List<List<string>> rows = [[]];
        var cell = new StringBuilder();
        var quoted = false;
        void EndCell()
        {
            rows[^1].Add(string.Join(' ', cell.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
            cell.Clear();
        }
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && quoted && i + 1 < text.Length && text[i + 1] == '"') { cell.Append(c); i++; }   // "" steht für ein Anführungszeichen
            else if (c == '"') quoted = !quoted;
            else if (c == separator && !quoted) EndCell();
            else if (c is '\r' or '\n' && !quoted)
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndCell();
                rows.Add([]);
            }
            else cell.Append(c);
        }
        EndCell();
        return rows;
    }
}

static class Files
{
    /// Schreibt erst daneben und tauscht dann: Nach einem Absturz steht nie eine halbe Datei da.
    public static void Write(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".neu", data);
        File.Move(path + ".neu", path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Book.Store))]
[JsonSerializable(typeof(Settings))]
sealed partial class BookJson : JsonSerializerContext;
