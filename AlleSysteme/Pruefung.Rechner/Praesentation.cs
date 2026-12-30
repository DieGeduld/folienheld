using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Folienheld.Pruefung;

static partial class Checks
{
    /// Der Rechner, wie ihn die App sieht, mit nachgebautem PowerPoint
    sealed class Desk : IDesktop
    {
        public FakePowerPoint? Office = new();
        /// Statt eines Windows-PCs, siehe Mac.cs
        public bool Mac { get; init; }
        public FakeScript Script => field ??= new(() => Office);
        public readonly ConcurrentQueue<string> Seen = new();
        public string Name { get; init; } = "Klassen-PC";
        public string Folder { get; init; } = Checks.Folder();
        public IPowerPoint PowerPoint => field ??= Mac ? new MacPowerPoint(Script, Path.Combine(Folder, "ausgang"), Path.Combine(Folder, "folienbilder")) : new PowerPoint(_ => Office);
        public void ShowToFront() => Seen.Enqueue("nach vorn");
        public void Laser(double x, double y, double aspect, string color, double size) => Seen.Enqueue(FormattableString.Invariant($"Punkt {x} {y} {aspect:0.00} {color} {size}"));
        public void LaserOff() { if (Seen.LastOrDefault() is { } last && last.StartsWith("Punkt") && last != "Punkt aus") Seen.Enqueue("Punkt aus"); }
        public byte[] Protect(byte[] data) => [.. data.Select(b => (byte)(b ^ 0x55))];
        public byte[] Unprotect(byte[] data) => Protect(data);
        public bool StartsAtLogin { get; set; }
        public bool InTray => !Mac;
        public Updater? Updates { get; init; }
        public Func<CancellationToken, IAsyncEnumerable<Nearby>>? Bluetooth { get; init; }
        public bool BluetoothOff { get; set; }
        /// Andere Programme gibt es hier nicht. Sonst klappte `Open` das Fenster nach 10 s zu, mitten in einer späteren Prüfung.
        public bool InFront(Avalonia.Controls.Window window) => true;
    }

    /// Fünf Folien: Die zweite hat zwei Klicks, die dritte ist ausgeblendet.
    static FakeSlide[] Five() => [new("Eins:\rBegrüßen\vund Heft"), new("Zwei", clicks: 2), new("Versteckt", hidden: true), new(), new("Fünf")];

    /// Rechner und Handy, schon gekoppelt und verbunden. Dazwischen läuft die echte, verschlüsselte Verbindung.
    sealed class Room(int port, bool mac = false, Updater? updates = null) : IAsyncDisposable
    {
        public readonly Desk Desk = new() { Mac = mac, Updates = updates };
        public readonly ConcurrentQueue<Message> Heard = new();
        public Station Station = null!;
        public Phone Phone = null!;
        byte[]? remembered;

        public State? State => Heard.OfType<State>().LastOrDefault();
        public Deck? Deck => Heard.OfType<Deck>().LastOrDefault();
        public string Text => State is not { } s ? "nichts" : $"{s.Phase} {s.Slide}/{s.Count} Klick {s.Step}/{s.Steps}{(s.Black ? " schwarz" : "")}";

        public void Open()
        {
            Station = new(Desk, port: port, phone: IPAddress.Loopback);
            Station.Start();
            Wake();
        }

        public void Wake()
        {
            Phone = new("iPhone", remembered, d => remembered = d, port);
            Phone.Received += Heard.Enqueue;
            Phone.Start();
        }

        public async Task<bool> Pair()
        {
            Station.Computer.Pair();
            if (!await Until(() => Station.Computer.Code is not null) || !Phone.Scan(Station.Computer.Code!)) return false;
            if (!await Until(() => Station.Computer.Asking is not null && Phone.Asking is not null) || Station.Computer.Asking!.Number != Phone.Asking!.Number) return false;
            Station.Computer.Answer(Station.Computer.Asking, true);
            return await Until(() => Station.Computer.Peer is not null && Phone.Peer is not null);
        }

        /// Schickt einen Befehl und wartet auf den Stand danach.
        public async Task<string> Do(Message m)
        {
            var before = Heard.OfType<State>().Count();
            await Phone.Send(m);
            await Until(() => Heard.OfType<State>().Count() > before);
            return Text;
        }

        public async ValueTask DisposeAsync()
        {
            await Phone.Stop();
            await Station.Stop();
        }
    }

    static async Task Control()
    {
        Equal("Nummern: sichtbar", string.Join(",", Enumerable.Range(1, 5).Select(new Slides([false, false, true, false, false]).Visible)), "1,2,2,3,4");
        Equal("Nummern: in der Datei", string.Join(",", Enumerable.Range(0, 6).Select(n => new Slides([false, false, true, false, false]).Position(n)?.ToString() ?? "-")), "-,1,2,4,5,-");
        Equal("Nummern: erste ausgeblendet", (new Slides([true, false]).Visible(1), new Slides([true, false]).Position(1)), (1, 2));

        var office = new FakePowerPoint();
        FakePowerPoint? running = null;
        var idle = false;
        var ppt = new PowerPoint(i => { idle = i; return running; });
        Equal("PowerPoint zu", (await ppt.Look()).Phase, Phase.NoPowerPoint);
        running = office;
        Equal("nichts offen", (await ppt.Look()).Phase, Phase.NoPresentation);
        office.Locked.Add(new object());
        Check("geschützte Ansicht erkannt", (await ppt.Look()) is { Phase: Phase.NoPresentation, Blocked: { Length: > 0 } });
        office.Locked.Clear();
        Check("nichts offen: hält ein PowerPoint, das sich beendet, nicht fest", idle);

        var one = office.Open("Eins.pptx", @"C:\Schule\", Five());
        var two = office.Open("Zwei.pptx", @"C:\Schule\", new FakeSlide());
        Check("bearbeiten", await ppt.Look() is { Phase: Phase.Editing, Title: "Zwei.pptx", File: @"C:\Schule\Zwei.pptx", Total: 1, Position: 0, Open: ["Eins.pptx", "Zwei.pptx"], Saved: { Length: > 10 } });
        await ppt.Perform(new Choose("Eins.pptx"), default);
        Equal("andere gewählt", (await ppt.Look()).Title, "Eins.pptx");
        Check("etwas offen: jedes Mal anhängen", !idle);
        office.Active = one;
        Equal("im PowerPoint gewechselt", (await ppt.Look()).Title, "Eins.pptx");
        office.Active = two;
        Equal("danach gilt wieder die aktive", (await ppt.Look()).Title, "Zwei.pptx");
        await ppt.Perform(new Choose("Eins.pptx"), default);
        await ppt.Perform(new StartShow(), default);
        Check("die gewählte läuft", office.Shows is [var show] && show.Presentation == one);
        Equal("Notizen ohne Notizseite", await ppt.Notes(one.FullName, 4), "");
        Equal("Notizen mit Absätzen", await ppt.Notes(one.FullName, 1), "Eins:\nBegrüßen\nund Heft");
        Equal("Folienbild", Encoding.UTF8.GetString(await ppt.Picture(one.FullName, 5, 640, 16.0 / 9)), "JPG 5 640x360");
        var pictures = Directory.GetFiles(Path.GetTempPath(), "folienheld-*.jpg");   // Andere Teile der Prüfung malen vielleicht gerade auch.
        Check("keine Bilder übrig", await Until(() => !pictures.Any(File.Exists)));
        office.Shows.Clear();
        office.Decks.Clear();
        office.Active = null;
        Equal("alles geschlossen", (await ppt.Look()).Phase, Phase.NoPresentation);
        var refused = await Record(() => ppt.Perform(new Next(), default));
        Equal("ohne Präsentation", refused?.Message, "Keine Präsentation geöffnet.");
    }

    static async Task<Exception?> Record(Func<Task> action)
    {
        try { await action(); return null; }
        catch (Exception e) { return e; }
    }

    static async Task Pairing()
    {
        await using var room = new Room(47701);
        room.Open();
        Check("koppeln mit QR-Code und Zahl", await room.Pair());
        Check("Stand kommt an", await Until(() => room.State is { Phase: Phase.NoPresentation }));
        Check("Klassen kommen an", await Until(() => room.Heard.OfType<Classes>().Any()));
        var file = Path.Combine(room.Desk.Folder, "kopplungen");
        Check("Kopplung liegt verschlüsselt", File.Exists(file) && !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("iPhone"));

        // Ordner nicht beschreibbar, etwa weil die Platte voll ist: An derselben Stelle liegt eine Datei.
        Directory.Delete(room.Desk.Folder, recursive: true);
        File.WriteAllText(room.Desk.Folder, "");
        room.Station.Settings = new("Gelb");
        room.Station.Book.Put(Seating.New("3B"));
        Check("nicht speicherbar: läuft weiter und sagt es", room.Station.Settings.LaserColor == "Gelb" && room.Station.Book.Trouble?.Contains("nicht speichern") == true);
        File.Delete(room.Desk.Folder);
        room.Station.Book.Put(Seating.New("4A"));
        Check("wieder speicherbar: Hinweis weg, nichts verloren", room.Station.Book.Trouble is null && new Book(room.Desk.Folder).Plans.Count == 2);
    }

    static Task Remote() => Remote(new(47702));

    static async Task Remote(Room place)
    {
        await using var room = place;
        var deck = room.Desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Open();
        await room.Pair();
        Check("Präsentation mit Notizen", await Until(() => room.Deck is { Count: 4, Notes: ["Eins:\nBegrüßen\nund Heft", "Zwei", "", "Fünf"], Aspect: > 1.77 and < 1.78 }));
        Check("Stand nennt sie", await Until(() => room.State is { Phase: Phase.Editing, Title: "Planeten.pptx", Slide: 0, Count: 4, Preparing: false } s && s.Deck == room.Deck!.Id));
        Equal("ohne Show geht Weiter nicht", (await room.Do(new Next()), room.Heard.OfType<Problem>().LastOrDefault()?.Text), ("Editing 0/4 Klick 0/0", "Keine Bildschirmpräsentation läuft."));

        Equal("Show starten", await room.Do(new StartShow()), "Showing 1/4 Klick 0/0");
        Check("und nach vorn holen", room.Desk.Seen.Contains("nach vorn"));
        Check("Fehler ist weg", room.Station.Show.Problem is null);
        Equal("Folie 2", await room.Do(new Next()), "Showing 2/4 Klick 0/2");
        Equal("erster Klick", await room.Do(new Next()), "Showing 2/4 Klick 1/2");
        Equal("zweiter Klick", await room.Do(new Next()), "Showing 2/4 Klick 2/2");
        Equal("über die ausgeblendete hinweg", await room.Do(new Next()), "Showing 3/4 Klick 0/0");
        Equal("zurück in den Endzustand", await room.Do(new Previous()), "Showing 2/4 Klick 2/2");
        Equal("springen hinter die ausgeblendete", await room.Do(new GoTo(4)), "Showing 4/4 Klick 0/0");
        Equal("schwarz", await room.Do(new Black(true)), "Showing 4/4 Klick 0/0 schwarz");
        Equal("wieder an", await room.Do(new Black(false)), "Showing 4/4 Klick 0/0");
        Equal("Folie, die es nicht gibt", await room.Do(new GoTo(99)), "Showing 4/4 Klick 0/0");
        Equal("am Ende", await room.Do(new Next()), "Showing 4/4 Klick 0/0");

        ((FakeView)room.Desk.Office.Shows[0].View).GotoSlide(2);
        Check("am Rechner geblättert", await Until(() => room.State is { Slide: 2 }, 1));
        var before = room.Heard.OfType<State>().Count();
        await Task.Delay(1000);
        Equal("ohne Änderung bleibt es still", room.Heard.OfType<State>().Count(), before);

        room.Station.Settings = new("Blau", 2);
        await room.Phone.Send(new Laser(0.25, 0.5));
        Check("Laserpunkt in Farbe und Größe", await Until(() => room.Desk.Seen.LastOrDefault() == "Punkt 0.25 0.5 1.78 #1E6BFF 2"), room.Desk.Seen.LastOrDefault() ?? "");
        await room.Phone.Send(new Laser(1.2, 0.5));
        Check("neben der Folie aus", await Until(() => room.Desk.Seen.LastOrDefault() == "Punkt aus"));
        await room.Phone.Send(new Laser(0.5, 0.5));
        Check("wieder auf der Folie", await Until(() => room.Desk.Seen.LastOrDefault() == "Punkt 0.5 0.5 1.78 #1E6BFF 2"));
        await room.Phone.Send(new LaserOff());
        Check("losgelassen", await Until(() => room.Desk.Seen.LastOrDefault() == "Punkt aus"));

        Equal("Show beenden", await room.Do(new EndShow()), "Editing 0/4 Klick 0/0");
        var lights = room.Desk.Seen.Count;
        await room.Phone.Send(new Laser(0.5, 0.5));
        await Task.Delay(100);
        Equal("ohne Show kein Laserpunkt", room.Desk.Seen.Count, lights);
        room.Desk.Office.Close(deck);
        Check("geschlossen", await Until(() => room.State is { Phase: Phase.NoPresentation, Deck: null, Count: 0 }));
        room.Desk.Office = null;
        Check("PowerPoint beendet", await Until(() => room.State is { Phase: Phase.NoPowerPoint }));

        var plan = Seating.New("3B") with { Rows = 1, Cols = 2, Seats = ["Anna", "Ben"] };
        room.Station.Book.Put(plan);
        Check("neue Klasse kommt ans Handy", await Until(() => room.Heard.OfType<Classes>().LastOrDefault() is { Plans: [{ Name: "3B" }] }));
        await room.Phone.Send(new Mark(plan.Id, "Ben", 1));
        Check("Mitarbeit kommt zurück", await Until(() => room.Heard.OfType<Classes>().LastOrDefault()?.Today.GetValueOrDefault(plan.Id)?.GetValueOrDefault("Ben") == 1));
    }

    static Task Pictures() => Pictures(new(47703));

    static async Task Pictures(Room place)
    {
        await using var room = place;
        room.Desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Open();
        await room.Pair();
        await Until(() => room.Deck is not null);
        string Got() => string.Join(", ", room.Heard.OfType<SlideImage>().Select(i => $"{i.Slide}: {Encoding.UTF8.GetString(i.Jpeg.Span)}"));
        await room.Phone.Send(new NeedImages(room.Deck!.Id, [3, 1, 77, 4], 1280));
        await Until(() => room.Heard.OfType<SlideImage>().Count() == 3);
        Equal("Bilder in der gewünschten Reihenfolge", Got(), "3: JPG 4 1280x720, 1: JPG 1 1280x720, 4: JPG 5 1280x720");
        room.Heard.Clear();
        await room.Phone.Send(new NeedImages("andere", [1], 1280));
        await room.Phone.Send(new NeedImages(room.Station.Show.State.Deck!, [2], 100_000));
        await Until(() => room.Heard.OfType<SlideImage>().Any());
        Equal("nur für die richtige Präsentation, Breite begrenzt", Got(), "2: JPG 2 1920x1080");
    }

    static async Task Editing()
    {
        await using var room = new Room(47704);
        var deck = room.Desk.Office!.Open("Planeten.pptx", "https://d.docs.live.net/123/", Five());
        room.Open();
        await room.Pair();
        await Until(() => room.Deck is not null);
        var first = room.Deck!.Id;
        deck.All[0].Notes = "Neu";
        for (var i = 1; i <= 4; i++) { deck.LastSave = deck.LastSave!.Value.AddSeconds(i); await Task.Delay(500); }   // speichert laufend von selbst
        Equal("während des Speicherns bleibt es ruhig", room.Heard.OfType<Deck>().Count(), 1);
        Check("danach neue Notizen und neue Kennung", await Until(() => room.Deck is { Notes: ["Neu", ..] } d && d.Id != first, 4));
        var second = room.Deck!.Id;
        deck.All[0].Away = true;
        await Task.Delay(700);
        Equal("ausgeblendet, noch nicht gespeichert", room.Deck!.Id, second);
        Equal("spätestens beim Start der Show gilt es", await room.Do(new StartShow()), "Showing 1/3 Klick 0/2");
        Check("und die Bilder bekommen eine neue Kennung", await Until(() => room.Deck is { Count: 3 } d && d.Id != second && room.State!.Deck == d.Id));
        deck.All.Add(new("Sechs"));
        Check("Folie dazu, sofort", await Until(() => room.Deck is { Count: 4 }, 2));

        // Noch schnell etwas ändern und gleich starten: Am Handy darf die Show nicht mit den alten Bildern laufen.
        async Task<bool> Fresh(string what)
        {
            await room.Do(new EndShow());
            await Task.Delay(400);   // Stand vor der Änderung
            var before = room.Deck!.Id;
            deck.All[1].Notes = what;
            if (what.StartsWith("gespeichert")) deck.LastSave = deck.LastSave!.Value.AddMinutes(1);
            else deck.Saved = 0;
            await room.Do(new StartShow());
            return await Until(() => room.Deck is { } d && d.Notes[0] == what && d.Id != before && room.State!.Deck == d.Id, 1);
        }
        Check("gespeichert und sofort gestartet: neue Bilder", await Fresh("gespeichert"));
        Check("ungespeichert gestartet: neue Bilder", await Fresh("ungespeichert"));
        Check("wieder geändert, wieder neu", await Fresh("noch einmal"));
        deck.Saved = -1;
        await room.Do(new EndShow());
        await room.Do(new StartShow());
        var steady = room.Deck!.Id;
        await room.Do(new EndShow());
        await room.Do(new StartShow());
        await Task.Delay(500);
        Equal("unverändert gestartet: Bilder bleiben", room.Deck!.Id, steady);

        room.Desk.Office.Close(deck);
        var ids = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            await Until(() => room.State is { Phase: Phase.NoPresentation });
            var count = room.Heard.OfType<Deck>().Count();
            var unsaved = room.Desk.Office.Open("Präsentation1", "", new FakeSlide());
            await Until(() => room.Heard.OfType<Deck>().Count() > count);
            ids.Add(room.Deck!.Id);
            room.Desk.Office.Close(unsaved);
        }
        Check("zwei nie gespeicherte Präsentationen verwechselt das Handy nicht", ids[0] != ids[1]);
    }

    static async Task Busy()
    {
        await using var room = new Room(47705);
        var office = room.Desk.Office!;
        office.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Open();
        await room.Pair();
        await Until(() => room.Deck is not null);
        await room.Do(new StartShow());
        office.Refusals = 5;
        Equal("kurz beschäftigt: Befehl klappt trotzdem", await room.Do(new Next()), "Showing 2/4 Klick 0/2");
        Check("ohne Meldung", !room.Heard.OfType<Problem>().Any());

        office.Refusals = int.MaxValue;   // ein Dialog ist offen
        for (var i = 0; i < 3; i++) await room.Phone.Send(new Next());
        await room.Phone.Send(new NeedImages(room.Deck!.Id, [2], 640));
        Check("lange beschäftigt: Meldung am Handy", await Until(() => room.Heard.OfType<Problem>().Any(p => p.Text.Contains("Dialog"))));
        Equal("Stand bleibt stehen", room.Text, "Showing 2/4 Klick 0/2");
        office.Refusals = 0;
        await Task.Delay(1000);
        Equal("alte Befehle blättern nicht nachträglich", room.Text, "Showing 2/4 Klick 0/2");
        Check("das Folienbild kommt nach dem Dialog", await Until(() => room.Heard.OfType<SlideImage>().Any(i => i.Slide == 2)));
        Equal("danach geht es weiter", await room.Do(new Next()), "Showing 2/4 Klick 1/2");

        office.Close(office.Decks[0]);
        office.Locked.Add(new object());
        Check("Hinweis auf die geschützte Ansicht", await Until(() => room.Station.Show.Problem?.Contains("Bearbeitung aktivieren") == true && room.Heard.OfType<Problem>().Last().Text == room.Station.Show.Problem));
        await room.Phone.Stop();
        await Until(() => room.Station.Computer.Peer is null);
        room.Heard.Clear();
        room.Wake();
        Check("auch für ein Handy, das erst danach kommt", await Until(() => room.Heard.OfType<Problem>().Any()));
        office.Locked.Clear();
        Check("verschwindet wieder", await Until(() => room.Station.Show.Problem is null));
    }

    static async Task Return()
    {
        await using var room = new Room(47706);
        room.Desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Open();
        await room.Pair();
        await room.Do(new StartShow());
        await room.Do(new Next());
        await room.Phone.Stop();
        await Until(() => room.Station.Computer.Peer is null);
        room.Heard.Clear();
        room.Wake();
        Check("zurück in der App: alles wieder da", await Until(() => room.State is { Slide: 2 } && room.Deck is { Count: 4 } && room.Heard.OfType<Classes>().Any()));

        // Neustart am Rechner
        await room.Station.Stop();
        room.Heard.Clear();
        var again = new Station(new Desk { Folder = room.Desk.Folder, Office = room.Desk.Office }, port: 47706, phone: IPAddress.Loopback);
        again.Start();
        Check("Rechner neu gestartet: verbindet sich ohne Koppeln", await Until(() => again.Computer.Peer is not null && room.State is { Slide: 2 }, 8));
        await again.Stop();
    }
}
