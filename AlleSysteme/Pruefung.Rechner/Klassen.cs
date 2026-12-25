using System.Text;

namespace Folienheld.Pruefung;

static partial class Checks
{
    static string Row(SeatingPlan p, int r) => string.Join("|", p.Seats[(r * p.Cols)..((r + 1) * p.Cols)]);

    static Task Seats()
    {
        var plan = Seating.FromCsv("3B", Encoding.UTF8.GetBytes("\uFEFFAnna;Ben;;Zoë\r\n;Clara;\"Groß; Max\";\r\n;;;\r\n"), out var none);
        Equal("CSV: Größe ohne leere Ränder", (plan.Rows, plan.Cols), (2, 4));
        Equal("CSV: erste Reihe", Row(plan, 0), "Anna|Ben||Zoë");
        Equal("CSV: Strichpunkt im Namen", Row(plan, 1), "|Clara|Groß; Max|");
        Equal("CSV: alter Zeichensatz von Windows", Row(Seating.FromCsv("x", Encoding.Latin1.GetBytes("Jürgen;Zoë\r\n"), out _), 0), "Jürgen|Zoë");
        Equal("CSV: Komma und \"\"", Row(Seating.FromCsv("x", "\"Huber, Eva\",\"Max \"\"Mäx\"\" Moser\"\n"u8.ToArray(), out _), 0), "Huber, Eva|Max \"Mäx\" Moser");
        Equal("CSV: Zeilenumbruch in der Zelle", Row(Seating.FromCsv("x", "\"Eva\nHuber\";Ben"u8.ToArray(), out _), 0), "Eva Huber|Ben");
        Equal("CSV: leere Datei", Seating.FromCsv("x", [], out _).Seats.Length, 1);
        var list = Seating.FromCsv("x", Encoding.UTF8.GetBytes(string.Join('\n', Enumerable.Range(1, 28).Select(n => $"Kind {n}"))), out var lost);
        Equal("CSV: zu große Tabelle nennt die fehlenden Namen", (none, list.Rows, list.Cols, lost), (0, 15, 1, 13));

        Equal("kleinste Größe ohne Verlust", plan.Needed(), (2, 4));
        var larger = plan.Resize(3, 5);
        Equal("größer: Namen bleiben am Platz", (Row(larger, 0), Row(larger, 1), Row(larger, 2)), ("Anna|Ben||Zoë|", "|Clara|Groß; Max||", "||||"));
        Equal("und wieder zurück, aber nie auf Kosten eines Namens", string.Join("|", larger.Resize(1, 1).Seats), string.Join("|", plan.Seats));
        return Task.CompletedTask;
    }

    static Task Marks()
    {
        var folder = Folder();
        var book = new Book(folder);
        var plan = Seating.New("3B") with { Rows = 1, Cols = 3, Seats = ["Anna", "", "Ben;jamin"] };
        book.Put(plan);
        foreach (var delta in new[] { 1, 1, 1, -1, 5 }) book.Mark(new(plan.Id, "Anna", delta));   // mehr als einer auf einmal zählt als einer
        book.Mark(new(plan.Id, "Ben;jamin", 1));
        book.Mark(new(plan.Id, "Ben;jamin", -1));
        book.Mark(new(plan.Id, "Ben;jamin", -1));   // unter null geht es nicht
        book.Mark(new(plan.Id, "Unbekannt", 1));
        book.Mark(new("falsch", "Anna", 1));
        book.Mark(new(plan.Id, "", 1));
        Equal("Mitarbeit zählt", string.Join(",", book.Classes.Today[plan.Id]), "[Anna, 3]");
        var again = new Book(folder);
        Equal("nach einem Neustart noch da", string.Join(",", again.Classes.Today[plan.Id]), "[Anna, 3]");
        again.Put(plan with { Seats = ["", "", "Ben;jamin"] });
        Equal("Tabelle für Excel", again.Export(plan.Id), $"\uFEFFName;{Book.Today}\r\n\"Ben;jamin\";\r\nAnna;++\r\n");
        again.Delete(plan.Id);
        Check("gelöscht samt Einträgen", again.Plans.Count == 0 && !File.ReadAllText(Path.Combine(folder, "klassen.json")).Contains("Anna"));
        return Task.CompletedTask;
    }

    static Task Damaged()
    {
        // So schreibt es die jetzige Mac-App.
        var folder = Folder();
        var file = Path.Combine(folder, "klassen.json");
        File.WriteAllText(file, """{"log":{"7A0C":{"2026-12-24":{"Ida":2},"2026-12-25":{}}},"plans":[{"rows":1,"seats":["Ida","Leo"],"cols":2,"id":"7A0C","name":"4A"}]}""");
        var book = new Book(folder);
        Check("liest die Datei der Mac-App", book.Plans is [{ Name: "4A", Rows: 1, Cols: 2 }] && book.Lessons("7A0C") == 1 && book.Trouble is null);

        foreach (var (what, content) in new[] { ("halb", """{"plans":[{"id":"1","na"""), ("falsche Platzzahl", """{"log":{},"plans":[{"rows":2,"seats":["Ida"],"cols":2,"id":"1","name":"4A"}]}"""), ("leer", ""), ("null", "null") })
        {
            folder = Folder();
            file = Path.Combine(folder, "klassen.json");
            File.WriteAllText(file, content);
            book = new Book(folder);
            book.Put(Seating.New("Neu"));
            var aside = Directory.GetFiles(folder, "klassen unlesbar*");
            Check($"beschädigte Datei bleibt erhalten: {what}", aside is [var saved] && File.ReadAllText(saved) == content && book.Trouble?.Contains(saved) == true && new Book(folder).Plans.Count == 1);
        }

        folder = Folder();
        file = Path.Combine(folder, "klassen.json");
        File.WriteAllText(file, """{"log":{},"plans":[]}""");
        using (var inUse = OperatingSystem.IsWindows() ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None) : null)
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.None);
            book = new Book(folder);
            book.Put(Seating.New("Neu"));
        }
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Check("gerade nicht lesbar: nichts überschreiben", File.ReadAllText(file) == """{"log":{},"plans":[]}""" && book.Trouble is not null);
        return Task.CompletedTask;
    }
}
