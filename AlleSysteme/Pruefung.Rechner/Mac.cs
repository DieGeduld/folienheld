namespace Folienheld.Pruefung;

/// Spielt powerpoint.applescript mit derselben Nachbildung wie für Windows. Was es am Mac nicht gibt, etwa die Nummer des Klicks, verrät es nicht.
sealed class FakeScript(Func<FakePowerPoint?> running) : IMacOffice
{
    string chosen = "";
    /// Nummer eines Fehlers, den ab jetzt jeder Aufruf bringt, 0 für keinen
    public volatile int Trouble;
    public volatile int Exports;
    public volatile bool MayType, Lit;
    public TimeSpan ExportTakes = TimeSpan.Zero;
    public bool Awake { set => Lit = value; }

    public string? Script(params string[] command)
    {
        if (running() is not { } office) return null;
        if (Trouble != 0) throw new ScriptException(Trouble, "Fehler von macOS");
        if (office.Decks.Count == 0) return command[0] == "state" ? "nopres" : throw new ScriptException(1002, "Keine Präsentation geöffnet.");
        var show = office.Shows.FirstOrDefault();
        var deck = show?.Presentation as FakeDeck ?? office.Decks.Find(d => d.Name == chosen) ?? office.Active!;
        FakeView View() => show?.View as FakeView ?? throw new ScriptException(1001, "Keine Bildschirmpräsentation läuft.");
        FakeDeck At() => office.Decks.Find(d => d.FullName == command[1]) ?? throw new ScriptException(1004, "Die Präsentation ist nicht mehr offen.");
        int Position(FakeView v) => v.State == 5 ? 0 : ((FakePosition)v.Slide).SlideIndex;
        switch (command[0])
        {
            case "state":
                var place = show is null ? $"editing\t0\t{deck.All.Count}" : $"show\t{Position(View())}\t{deck.All.Count}";
                var mode = show is null ? "running" : View().State switch { 3 => "black", 5 => "done", _ => "running" };
                return $"{place}\t{deck.Name}\t{deck.FullName}\t{mode}\t{(show is null ? "" : "1728 0 3648 1080")}\t{string.Join('\t', office.Decks.Select(d => d.Name))}";
            case "choose": chosen = command[1]; break;
            case "start": ((FakeStarter)deck.SlideShowSettings).Run(); break;
            case "stop": View().Exit(); break;
            case "next": View().Next(); break;
            case "previous": View().Previous(); break;
            case "black": View().State = 3; break;
            case "unblack": View().State = 1; break;
            case "check": View(); break;
            case "goto":
                for (var target = int.Parse(command[1]); Position(View()) != target;) if (Position(View()) < target) View().Next(); else View().Previous();
                break;
            case "slides": return $"960 540\n{string.Join('\n', At().All.Select(s => $"{(s.Away ? "true" : "false")} {s.Clicks}"))}";
            case "notes": return At().All[int.Parse(command[2]) - 1].Notes ?? "";
            case "export":
                Exports++;
                Thread.Sleep(ExportTakes);
                File.WriteAllLines(command[2], At().All.Select((s, i) => (s.Away, Text: $"JPG {i + 1}{s.Title}")).Where(s => !s.Away).Select(s => s.Text));
                break;
            default: throw new ScriptException(1003, $"Unbekannter Befehl: {command[0]}");
        }
        return "ok";
    }

    public bool Type(int position)
    {
        if (MayType) ((FakeView)running()!.Shows[0].View).GotoSlide(position);
        return MayType;
    }

    public byte[] Page(string pdf, int number, int width, int height) => System.Text.Encoding.UTF8.GetBytes($"{File.ReadAllLines(pdf)[number - 1]} {width}x{height}");
}

static partial class Checks
{
    // Was das Handy sieht, ist am Mac dasselbe wie unter Windows.
    static Task RemoteMac() { part.Value = "Mac: "; return Remote(new(47708, mac: true)); }
    static Task PicturesMac() { part.Value = "Mac: "; return Pictures(new(47709, mac: true)); }

    static async Task Mac()
    {
        part.Value = "Mac: ";
        var folder = Folder();
        var file = folder + "/Planeten.pptx";   // so nennt es die Nachbildung auch unter Windows, wo diese Prüfung mitläuft
        File.WriteAllText(file, "");
        FakePowerPoint? running = null;
        var script = new FakeScript(() => running);
        MacPowerPoint Fresh() => new(script, Path.Combine(folder, "ausgang"), Path.Combine(folder, "bilder"));
        var ppt = Fresh();

        Equal("PowerPoint zu", (await ppt.Look()).Phase, Phase.NoPowerPoint);
        var office = running = new();
        Equal("nichts offen", (await ppt.Look()).Phase, Phase.NoPresentation);
        script.Trouble = -1743;
        Check("nicht erlaubt: sagt, wo", (await ppt.Look()).Blocked?.Contains("Automation") == true);
        Check("und auch bei einem Befehl", (await Record(() => ppt.Perform(new Next(), Second))) is InvalidOperationException e && e.Message.Contains("Automation"));
        script.Trouble = -609;
        Equal("beendet sich gerade", (await ppt.Look()).Phase, Phase.NoPowerPoint);
        script.Trouble = -1712;
        Check("Dialog offen", (await Record(() => ppt.Perform(new Next(), Second))) is TimeoutException { Message: PowerPoint.Dialog });
        script.Trouble = 0;

        var deck = office.Open("Planeten.pptx", folder + "/", Five());
        var glance = await ppt.Look();
        Check("bearbeiten", glance is { Phase: Phase.Editing, Title: "Planeten.pptx", Total: 5, Position: 0, Open: ["Planeten.pptx"], Saved: { Length: > 10 } } && glance.File == file && ppt.Stage is null && !script.Lit);
        await ppt.Read(file);
        Equal("ohne Show kein Tippen", (await Record(() => ppt.Perform(new GoTo(2), Second)))?.Message, "Keine Bildschirmpräsentation läuft.");

        // Klicks mitzählen. Die Fälle stehen so auch in RemoteKitTests.swift.
        async Task<string> Do(Message? m)
        {
            if (m is not null) await ppt.Perform(m, Second);
            var g = await ppt.Look();
            return $"{g.Position}: {g.Step}/{g.Steps}{(g.Black ? " schwarz" : "")}";
        }
        Equal("Show beginnt vorn", await Do(new StartShow()), "1: 0/0");
        Check("Fenster der Show bekannt, Bildschirm bleibt an", ppt.Stage == new Stage(1728, 0, 3648, 1080) && script.Lit);
        Equal("vorwärts auf eine neue Folie", await Do(new Next()), "2: 0/2");
        Equal("erster Klick", await Do(new Next()), "2: 1/2");
        Equal("nachsehen zählt nicht mit", await Do(null), "2: 1/2");
        Equal("zweiter Klick", await Do(new Next()), "2: 2/2");
        Equal("nächste Folie", await Do(new Next()), "4: 0/0");
        Equal("rückwärts: Endzustand", await Do(new Previous()), "2: 2/2");
        Equal("Klick zurück", await Do(new Previous()), "2: 1/2");
        Equal("schwarz", await Do(new Black(true)), "2: 1/2 schwarz");
        Equal("wieder an", await Do(new Black(false)), "2: 1/2");
        Equal("schrittweise nach hinten", await Do(new GoTo(5)), "5: 0/0");
        Equal("schrittweise zurück: Endzustand", await Do(new GoTo(2)), "2: 2/2");
        script.MayType = true;
        await Do(new GoTo(5));
        Equal("getippt zurück: Anfang", await Do(new GoTo(2)), "2: 0/2");
        Equal("danach zählt der Klick", await Do(new Next()), "2: 1/2");
        Equal("getippt auf dieselbe Folie: Anfang", await Do(new GoTo(2)), "2: 0/2");
        await Do(new GoTo(5));
        Equal("am Ende", await Do(new Next()), "5: 0/0");
        await ppt.Perform(new EndShow(), Second);
        Check("Show zu Ende: Bildschirm darf wieder ausgehen", await ppt.Look() is { Phase: Phase.Editing } && ppt.Stage is null && !script.Lit);

        // Folienbilder: alle auf einmal, das dauert, also so selten wie möglich
        async Task<string> Picture(MacPowerPoint from, int position) => System.Text.Encoding.UTF8.GetString(await from.Picture(file, position, 1280, 16.0 / 9));
        script.ExportTakes = TimeSpan.FromSeconds(2);
        var preparing = ppt.Prepare(file);
        await Until(() => script.Exports == 1);
        Check("während der Ausgabe: Befehl sagt, warum", (await Record(() => ppt.Perform(new StartShow(), TimeSpan.FromSeconds(0.2)))) is TimeoutException late && late.Message.Contains("Folienbilder"));
        Check("ein Blick wartet nicht so lange", await Record(ppt.Look) is TimeoutException);
        await preparing;
        Equal("und geschieht nicht nachträglich", (await ppt.Look()).Phase, Phase.Editing);
        script.ExportTakes = TimeSpan.Zero;
        Equal("Bild hinter der ausgeblendeten Folie", await Picture(ppt, 4), "JPG 4 1280x720");
        await Picture(ppt, 1);
        await ppt.Read(file);
        await Picture(ppt, 1);
        Equal("dafür genügt eine Ausgabe", script.Exports, 1);
        ppt = Fresh();
        await ppt.Look();
        await ppt.Read(file);
        Equal("auch nach einem Neustart", (await Picture(ppt, 5), script.Exports), ("JPG 5 1280x720", 1));

        var before = (await ppt.Read(file)).Saved;
        deck.All[0].Title = " neu";
        File.SetLastWriteTimeUtc(file, new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc));   // gespeichert und gleich gestartet
        await ppt.Perform(new StartShow(), Second);
        await ppt.Look();
        var during = (await ppt.Read(file)).Saved;
        Equal("in der Show gelten die vorigen Bilder", (await Picture(ppt, 1), script.Exports), ("JPG 1 1280x720", 1));
        await ppt.Perform(new EndShow(), Second);
        var after = (await ppt.Look()).Saved;
        Check("danach fällt es auf", new[] { before, during, after }.Distinct().Count() == 3);
        await ppt.Read(file);
        Equal("und es gibt neue", (await Picture(ppt, 1), script.Exports), ("JPG 1 neu 1280x720", 2));
        deck.All[2].Away = false;
        await ppt.Read(file);
        Equal("eingeblendet: auch davon ein Bild", (await Picture(ppt, 3), script.Exports), ("JPG 3 1280x720", 3));

        script.ExportTakes = TimeSpan.FromMilliseconds(-2);   // dabei geht etwas schief
        File.SetLastWriteTimeUtc(file, new(2026, 12, 26, 13, 0, 0, DateTimeKind.Utc));
        await ppt.Read(file);
        await Record(() => ppt.Prepare(file));
        for (var i = 1; i < 4; i++) await Record(() => Picture(ppt, i));
        Equal("gescheitert: nicht für jedes Bild noch einmal", script.Exports, 4);
        script.ExportTakes = TimeSpan.Zero;
        for (var i = 0; i < 7; i++)
        {
            File.SetLastWriteTimeUtc(file, new(2026, 12, 26, 14, i, 0, DateTimeKind.Utc));
            await ppt.Read(file);
            await ppt.Prepare(file);
        }
        Equal("räumt auf", (Directory.GetFiles(Path.Combine(folder, "ausgang")).Length, Directory.GetFiles(Path.Combine(folder, "bilder")).Length), (0, 5));

        // Aus der Cloud oder nie gespeichert: Wann sich etwas ändert, verrät niemand.
        office.Close(deck);
        var cloud = office.Open("Wolke.pptx", "https://d.docs.live.net/123/", Five());
        var since = (await ppt.Look()).Saved;
        Equal("Cloud: bleibt gleich, solange sie offen ist", (await ppt.Look()).Saved, since);
        office.Close(cloud);
        await ppt.Look();
        office.Open("Wolke.pptx", "https://d.docs.live.net/123/", Five());
        Check("Cloud: nach dem Öffnen neu", (await ppt.Look()).Saved != since);
    }

    static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// Speichern und sofort starten, über die ganze Strecke bis zum Handy
    static async Task EditingMac()
    {
        part.Value = "Mac: ";
        await using var room = new Room(47710, mac: true);
        var folder = Folder() + "/";
        File.WriteAllText(folder + "Planeten.pptx", "");
        var deck = room.Desk.Office!.Open("Planeten.pptx", folder, Five());
        room.Open();
        await room.Pair();
        await Until(() => room.Deck is not null && room.Desk.Script.Exports == 1);
        var first = room.Deck!.Id;
        deck.All[0].Notes = "Neu";
        File.SetLastWriteTimeUtc(folder + "Planeten.pptx", new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc));
        await room.Do(new StartShow());
        Check("gespeichert und sofort gestartet: neue Notizen", await Until(() => room.Deck is { Notes: ["Neu", ..] } d && d.Id != first));
        var second = room.Deck!.Id;
        await room.Phone.Send(new NeedImages(second, [1], 640));
        Check("Bilder ohne Warten", await Until(() => room.Heard.OfType<SlideImage>().Any(i => i.Deck == second), 1) && room.Desk.Script.Exports == 1);
        await room.Do(new EndShow());
        Check("nach der Show die neuen Bilder", await Until(() => room.Deck!.Id != second && room.Desk.Script.Exports == 2));
        var third = room.Deck!.Id;
        await room.Do(new StartShow());
        await Task.Delay(500);
        Equal("unverändert gestartet: Bilder bleiben", room.Deck!.Id, third);
    }
}
