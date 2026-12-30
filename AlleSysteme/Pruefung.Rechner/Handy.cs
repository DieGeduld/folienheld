using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;

namespace Folienheld.Pruefung;

/// Prüft die App am Handy gegen die echte App am Rechner: ohne Geräte, ohne PowerPoint, aber über die echte Verbindung.
static partial class Checks
{
    /// Das Handy, wie es die App sieht. `Code` ist, was seine Kamera sieht.
    sealed class Hand : IHandset
    {
        public string Name => "iPhone";
        public string Asks => "Fragt dein iPhone?";
        public string Missing => "Fehlt die Erlaubnis?";
        public string Folder { get; init; } = Checks.Folder();
        public string Cache { get; init; } = Checks.Folder();
        public byte[]? Pairings { get; set; }
        public string? Code;
        public bool Broken;
        public int Radios, Taps;
        public bool Awake { get; set; }
        public void StartRadio(Phone phone) => Radios++;
        public bool BluetoothOff { get; set; }
        public Task<string?> ScanCode(Func<string, bool> accept) => Broken ? throw new InvalidOperationException("Kamera kaputt") : Task.FromResult(Code is null ? "Folienheld darf die Kamera nicht verwenden." : accept(Code) ? null : "Kein Code von Folienheld.");
        public void OpenSettings() { }
        public void Tap() => Taps++;
    }

    const string Either = "Beide Geräte brauchen dasselbe WLAN oder eingeschaltetes Bluetooth.", PhoneOff = "Bluetooth ist an deinem iPhone aus.", ComputerOff = "Bluetooth ist an diesem Rechner aus.";

    /// Die Beispielfolien als PowerPoint-Datei
    static FakeSlide[] Planets() => [.. Demo.Deck.Notes.Select((text, i) => new FakeSlide(text.Replace('\n', '\r'), clicks: i == 1 ? 2 : 0) { Draw = (w, h) => Scaled(Demo.Picture(i + 1), w, h) })];

    static byte[] Scaled(byte[] jpeg, int width, int height)
    {
        using var full = SKBitmap.Decode(jpeg);
        using var small = full.Resize(new SKImageInfo(width, height), SKSamplingOptions.Default);
        return small.Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();
    }

    /// Bluetooth ohne Funk
    static async IAsyncEnumerable<Nearby> Air(Phone phone, [EnumeratorCancellation] CancellationToken end)
    {
        while (true)
        {
            if (phone.Findable) yield return new("funk", ct =>
            {
                Packets here = new(), there = new();
                _ = here.Pump(() => 180, d => { there.Feed(d); return true; });
                _ = there.Pump(() => 180, d => { here.Feed(d); return true; });
                _ = phone.Serve(there.Open("funk"));
                return Task.FromResult(here.Open("funk"));
            });
            await Task.Delay(100, end);
        }
    }

    static async Task<bool> Introduce(Station station, Remote remote, Hand hand)
    {
        station.Computer.Pair();
        await Until(() => station.Computer.Code is not null);
        hand.Code = station.Computer.Code;
        await remote.Pair();
        if (!await Until(() => station.Computer.Asking is not null)) return false;
        station.Computer.Answer(station.Computer.Asking!, true);
        return await Until(() => remote.Online);
    }

    static async Task Slides()
    {
        // Im WLAN
        var hand = new Hand();
        var remote = new Remote(hand, 47709);
        var desk = new Desk();
        var deck = desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Planets());
        var station = new Station(desk, port: 47709, phone: IPAddress.Loopback);
        var needs = new ConcurrentQueue<NeedImages>();
        void Listen(Station s) => s.Computer.Received += m => { if (m is NeedImages need) needs.Enqueue(need); };
        string Asked() => string.Join(" | ", needs.Select(n => $"{string.Join(",", n.Slides)} zu {n.Width}"));
        Listen(station);
        station.Start();
        remote.Wake();
        Check("Handy: wartet erst nach dem ersten Koppeln auf Rechner", hand.Radios == 0 && !remote.Phone.Findable);
        Check("Handy: gekoppelt", await Introduce(station, remote, hand) && hand.Radios == 1);
        bool All() => remote.Deck is { Count: 6 } && remote.Loading is (6, 6) && Enumerable.Range(1, 6).All(n => remote.Picture(n) is not null);
        Check("Handy: lädt im WLAN alle Folien, groß", await Until(All) && Asked() == "1,2,3,4,5,6 zu 1280", Asked());
        var id = remote.Deck!.Id;

        // App zu und wieder auf: Die Bilder liegen noch da.
        await remote.Sleep();
        needs.Clear();
        remote = new(hand, 47709);
        remote.Wake();
        Check("Handy: verbindet sich nach dem Neustart ohne Koppeln, die Folien sind noch da", await Until(() => remote.Online && remote.Deck is not null) && remote.Picture(6) is { Length: > 1000 } && needs.IsEmpty);

        // Halbes Bild auf der Platte, und eins fehlt
        await remote.Sleep();
        File.WriteAllText(System.IO.Path.Combine(hand.Cache, "Folien", id, "3.jpg"), "Müll");
        File.Delete(System.IO.Path.Combine(hand.Cache, "Folien", id, "5.jpg"));
        remote = new(hand, 47709);
        remote.Wake();
        Check("Handy: lädt nur, was fehlt, und bittet nicht endlos um ein unlesbares Bild", await Until(() => remote.Picture(5) is not null) && Asked() == "5 zu 1280", Asked());

        // Andere Präsentation: alte Bilder weg
        desk.Office.Close(deck);
        desk.Office.Open("Andere.pptx", @"C:\Schule\", Planets()[..2]);
        Check("Handy: andere Präsentation, andere Bilder", await Until(() => remote.Deck is { Count: 2 } d && d.Id != id && remote.Picture(2) is not null) && remote.Picture(3) is null);
        Check("Handy: hebt nur die letzte Präsentation auf", await Until(() => Directory.GetDirectories(System.IO.Path.Combine(hand.Cache, "Folien")) is [var only] && System.IO.Path.GetFileName(only) == remote.Deck!.Id));

        // Ein Rechner mit böser Absicht
        var outside = System.IO.Path.Combine(hand.Cache, "fort");
        await station.Computer.Send(new Deck("../fort", 1, 1.5, [""]));
        await station.Computer.Send(new SlideImage("../fort", 1) { Jpeg = new byte[10] });
        await Task.Delay(200);
        Check("Handy: die Kennung führt nie aus dem Ordner hinaus", !Directory.Exists(outside));
        await station.Stop();
        await remote.Sleep();

        // Nur Bluetooth: Übers WLAN sucht der Rechner am falschen Anschluss.
        var far = new Hand();
        remote = new(far, 47711);
        var air = remote.Phone;
        var radio = new Desk { Bluetooth = ct => Air(air, ct) };
        radio.Office!.Open("Lang.pptx", @"C:\Schule\", [.. Planets(), .. Planets()]);
        station = new Station(radio, port: 47710, phone: IPAddress.Loopback);
        needs.Clear();
        Listen(station);
        station.Start();
        Check("Handy: gekoppelt über Bluetooth", await Introduce(station, remote, far) && remote.Phone.PeerRoute == Route.Bluetooth);
        Check("Handy: über Bluetooth klein und nur die nächsten", await Until(() => remote.Loading is (6, 6)) && Asked() == "1,2,3,4,5,6 zu 640", Asked());
        needs.Clear();
        remote.Send(new StartShow());
        await Until(() => remote.State is { Slide: 1 });
        remote.Send(new GoTo(4));
        Check("Handy: lädt beim Blättern voraus", await Until(() => remote.Picture(9) is not null) && Asked() == "7,8,9 zu 640", Asked());
        needs.Clear();
        remote.Overview = true;
        Check("Handy: für die Übersicht alle", await Until(() => remote.Loading is (3, 3) && remote.Picture(12) is not null) && Asked() == "10,11,12 zu 640", Asked());
        await station.Stop();
        needs.Clear();
        station = new Station(new Desk { Folder = radio.Folder, Office = radio.Office }, port: 47711, phone: IPAddress.Loopback);
        Listen(station);
        station.Start();
        Check("Handy: zurück im WLAN holt es die großen, die aktuelle zuerst", await Until(() => remote.Loading is (12, 12), 8) && Asked() == "4,5,6,7,8,9,10,11,12,3,2,1 zu 1280", Asked());
        await station.Stop();
        await remote.Sleep();
    }

    /// Läuft nach den Fenstern am Rechner, denn für beide gibt es nur einen Oberflächen-Thread.
    static async Task UsePhone()
    {
        var pictures = Directory.CreateDirectory(System.IO.Path.Combine(AppContext.BaseDirectory, "bilder")).FullName;
        var hand = new Hand();
        var remote = new Remote(hand, 47708);
        var desk = new Desk();
        var station = new Station(desk, port: 47708, phone: IPAddress.Loopback);
        var marks = new ConcurrentQueue<int>();
        station.Computer.Received += m => { if (m is Mark mark) marks.Enqueue(mark.Delta); };
        station.Start();
        var w = new Window { Width = 390, Height = 760, Content = new PhoneView(remote, hand) };
        w.Show();
        w.SetRenderScaling(2);
        remote.Wake();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

        // Koppeln
        Check("Handy: Willkommen, ohne gleich nach Erlaubnissen zu fragen", Says(w, "steuert PowerPoint") && Says(w, Either) && hand.Radios == 0);
        Picture("h01 Willkommen");
        Tap("Lizenzen");
        Check("Handy: Lizenzen", Says(w, "Avalonia – MIT") && !Says(w, "steuert PowerPoint"));
        Picture("h01 Lizenzen");
        Tap("Zurück");
        Check("Handy: von dort zurück", Says(w, "steuert PowerPoint") && !Says(w, "Avalonia"));
        Tap("Rechner koppeln");
        Check("Handy: Kamera nicht erlaubt", await Shown(() => Says(w, "Kamera nicht verwenden")) && Named<Button>(w, "Einstellungen öffnen").IsEffectivelyVisible);
        hand.Broken = true;
        Tap("Rechner koppeln");
        Check("Handy: Kamera geht nicht auf", await Shown(() => Says(w, "Kamera ließ sich nicht öffnen")));
        hand.Broken = false;
        await NoAnswer("Rechner koppeln");
        station.Computer.Pair();
        await Shown(() => station.Computer.Code is not null);
        hand.Code = "https://example.org";
        Tap("Rechner koppeln");
        Check("Handy: fremder Code", await Shown(() => Says(w, "Kein Code von Folienheld")));
        hand.Code = station.Computer.Code;
        Tap("Rechner koppeln");
        Check("Handy: zeigt die Zahl", await Shown(() => station.Computer.Asking is { } a && Says(w, a.Number) && Says(w, "Klassen-PC")));
        Picture("h02 Zahl");
        station.Computer.Answer(station.Computer.Asking!, true);
        Check("Handy: verbunden, PowerPoint ohne Datei", await Shown(() => Says(w, "Keine Präsentation geöffnet") && Says(w, "Klassen-PC")));
        Check("Handy: der Weg zu den anderen Rechnern steht da", Says(w, "Rechner wechseln oder koppeln"));

        // Start
        var other = desk.Office!.Open("Der Mond.pptx", @"C:\Schule\", Planets()[..1]);
        desk.Office.Open("Das Sonnensystem.pptx", @"C:\Schule\", Planets());
        Check("Handy: Folien bereit", await Shown(() => Says(w, "Das Sonnensystem.pptx") && Says(w, "6 Folien bereit")));
        Picture("h03 Start");
        var choice = Named<ComboBox>(w, "Präsentation");
        choice.SelectedIndex = 0;
        Check("Handy: andere Präsentation gewählt", await Shown(() => station.Show.State.Title == "Der Mond.pptx" && Says(w, "Der Mond.pptx") && Says(w, "1 Folie bereit")));
        desk.Office.Close(other);
        await Shown(() => Says(w, "Das Sonnensystem.pptx") && Says(w, "6 Folien bereit") && !choice.IsVisible);
        Check("Handy: ohne Show darf der Bildschirm ausgehen", !hand.Awake);
        Tap("Präsentation starten");
        Check("Handy: Show läuft, Bildschirm bleibt an", await Shown(() => Says(w, "1 / 6") && Says(w, "Licht aus")) && hand.Awake);

        // Blättern
        Tap("Weiter");
        await Shown(() => Says(w, "2 / 6"));
        Tap("Weiter");
        Check("Handy: weiter, mit Aufbau", await Shown(() => Says(w, "2 / 6") && Says(w, "Aufbau 1/2") && Says(w, "Zwergplanet")));
        Check("Handy: Bilder von dieser und der nächsten Folie", await Shown(() => Drawn() == 2));
        Picture("h04 Show");
        Tap("Zurück");
        Check("Handy: zurück", await Shown(() => Says(w, "2 / 6") && !Says(w, "Aufbau 1/2")));
        var size = remote.NotesSize;
        Tap("Notizen größer");
        Tap("Notizen größer");
        await Shown(() => remote.NotesSize == size + 4);
        Check("Handy: Schriftgröße bleibt gemerkt", new Remote(new Hand { Folder = hand.Folder }, 47712).NotesSize == size + 4);
        Tap("Notizen kleiner");
        Tap("Notizen kleiner");

        // Laserpointer
        var pad = w.GetVisualDescendants().OfType<Panel>().First(p => p.GetType().Name == "LaserPad");
        Point On(double x, double y) => pad.TranslatePoint(new(x * pad.Bounds.Width, y * pad.Bounds.Height), w)!.Value;
        bool Dot() => pad.GetVisualDescendants().Any(e => e is { Name: "Laserpunkt", IsVisible: true });
        string Light() => desk.Seen.LastOrDefault() ?? "";
        int Points() => desk.Seen.Count(s => s.StartsWith("Punkt 0"));
        hand.Taps = 0;
        var finger = w.TouchBegin(On(0.5, 0.5));
        Check("Handy: halten schaltet den Laserpointer an", await Shown(() => Light().StartsWith("Punkt 0.5 0.5 1.78")) && Dot() && hand.Taps == 1, Light());
        w.TouchMove(finger, On(0.75, 0.25));
        Check("Handy: er folgt dem Finger", await Shown(() => Light().StartsWith("Punkt 0.75 0.25")), Light());
        Picture("h05 Laserpointer");
        var resting = Points();
        await Task.Delay(300);
        Check("Handy: ruhender Finger sendet weiter", await Shown(() => Points() > resting + 5), $"{Points() - resting}");
        var second = w.TouchBegin(On(0.1, 0.1));
        w.TouchEnd(second, On(0.1, 0.1));
        await Shown(() => false, 0.1);
        Check("Handy: ein zweiter Finger stört nicht", Dot() && Light().StartsWith("Punkt 0.75 0.25"));
        w.TouchEnd(finger, On(0.75, 0.25));
        Check("Handy: loslassen schaltet ihn sofort aus", await Shown(() => Light() == "Punkt aus", 0.9) && !Dot());   // nach 1 s ginge er am Rechner von selbst aus
        var before = Points();
        finger = w.TouchBegin(On(0.3, 0.5));
        w.TouchMove(finger, On(0.5, 0.5));
        await Shown(() => false, 0.4);
        w.TouchEnd(finger, On(0.6, 0.5));
        Check("Handy: wischen löst nichts aus", Points() == before && !Dot() && station.Show.State.Slide == 2);

        // Menü
        Tap("Mehr");
        Picture("h06 Menü");
        Tap("Bildschirm schwarz");
        Check("Handy: schwarz", await Shown(() => station.Show.State.Black && Says(w, "Schwarz")));
        Tap("Mehr");
        Tap("Bild wieder an");
        Check("Handy: wieder an", await Shown(() => !station.Show.State.Black && !Says(w, "Schwarz")));
        Tap("Mehr");
        Tap("Folienübersicht");
        Check("Handy: Übersicht mit allen Folien", await Shown(() => Says(w, "Fertig") && Drawn() >= 6));
        Picture("h07 Übersicht");
        Tap("Folie 5");
        Check("Handy: springt und schließt die Übersicht", await Shown(() => Says(w, "5 / 6") && !Says(w, "Fertig")));

        // Was nicht geht, bleibt stehen, bis es wieder geht.
        desk.Office.Refusals = int.MaxValue;
        Tap("Weiter");
        Check("Handy: Meldung vom Rechner", await Shown(() => Says(w, "Dialog")));
        Picture("h08 Meldung");
        await Shown(() => false, 0.5);
        var stays = Says(w, "Dialog");
        desk.Office.Refusals = 0;
        Tap("Weiter");
        Check("Handy: sie bleibt stehen, bis wieder etwas geht", stays && await Shown(() => Says(w, "6 / 6") && !Says(w, "Dialog")) && Says(w, "Ende"));

        // Mitarbeit
        var plan = new Demo().Classes.Plans[0];
        station.Book.Put(Seating.New("4A"));
        station.Book.Put(plan);
        await Shown(() => remote.Classes.Plans.Length == 2);
        remote.Choose(plan.Id);
        foreach (var (name, count) in new[] { ("Ben", 1), ("Emma", 2), ("Mia", 3), ("Paul", 2) }) for (var i = 0; i < count; i++) station.Book.Mark(new(plan.Id, name, 1));
        await Shown(() => Says(w, "Mitarbeit"));
        w.GetVisualDescendants().OfType<RadioButton>().First(t => t.Content as string == "Mitarbeit").IsChecked = true;
        Check("Handy: Sitzplan mit Mitarbeit", await Shown(() => Says(w, "Hannes") && Says(w, "++") && Says(w, "heute: 8 ×") && Says(w, "Tafel")));
        int Count(string name) => station.Book.Classes.Today[plan.Id].GetValueOrDefault(name);
        Tap("Anna");
        Check("Handy: tippen zählt eine Meldung", await Shown(() => Count("Anna") == 1 && Says(w, "heute: 9 ×")));
        Picture("h09 Mitarbeit");
        Tap("Anna, 1 Meldung");
        Tap("Anna, 1 Meldung");
        Check("Handy: doppelt tippen nimmt genau eine zurück", await Shown(() => Count("Anna") == 0 && Says(w, "heute: 8 ×")) && marks.SequenceEqual([1, -1]), string.Join(",", marks));
        Tap("Anna");
        Tap("Anna");
        await Shown(() => false, 0.5);
        Check("Handy: ohne Meldung gibt es nichts zurückzunehmen", Count("Anna") == 0 && marks.Count == 2);
        Tap("Clara");
        Tap("David");
        Check("Handy: zwei Namen schnell hintereinander zählen beide", await Shown(() => Count("Clara") == 1 && Count("David") == 1));
        Tap("Zurück");
        Check("Handy: blättern geht auch hier", await Shown(() => Says(w, "5 / 6")));

        // Querformat, dunkel und iPad
        foreach (var (name, width, height) in new[] { ("quer", 750, 340), ("iPad", 1024, 1322), ("iPad quer", 1366, 960) })
        {
            (w.Width, w.Height) = (width, height);
            Picture($"h10 Mitarbeit {name}");
        }
        w.GetVisualDescendants().OfType<RadioButton>().First(t => t.Content as string == "Folien").IsChecked = true;
        foreach (var (name, width, height) in new[] { ("quer", 750, 340), ("iPad", 1024, 1322), ("iPad quer", 1366, 960) })
        {
            (w.Width, w.Height) = (width, height);
            await Shown(() => Drawn() == 2);
            Picture($"h11 Show {name}");
        }
        (w.Width, w.Height) = (390, 760);
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        await Shown(() => Drawn() == 2);
        Picture("h12 Show dunkel");

        // Abriss, während der Finger liegt
        await Shown(() => false, 0.1);
        finger = w.TouchBegin(On(0.4, 0.4));
        await Shown(() => Light().StartsWith("Punkt 0.4 0.4"));
        await station.Stop();
        Check("Handy: Abriss: Hinweis, Punkt aus, Stand und Notizen bleiben", await Shown(() => Says(w, "Verbindung unterbrochen") && !Dot() && Says(w, "5 / 6") && Says(w, "Jupiter")) && !hand.Awake);
        Check("Handy: und Befehle gehen gerade nicht", !Named<Button>(w, "Weiter").IsEffectivelyEnabled);
        Picture("h13 Abriss dunkel");
        before = Points();
        station = new Station(new Desk { Folder = desk.Folder, Office = desk.Office }, port: 47708, phone: IPAddress.Loopback);
        station.Start();
        Check("Handy: verbindet sich von selbst wieder", await Shown(() => Says(w, "5 / 6") && !Says(w, "Verbindung unterbrochen"), 8) && Named<Button>(w, "Weiter").IsEffectivelyEnabled);
        w.TouchMove(finger, On(0.6, 0.6));
        await Shown(() => false, 0.3);
        w.TouchEnd(finger, On(0.6, 0.6));
        Check("Handy: der alte Finger schaltet den Punkt nicht wieder ein", Points() == before && !Dot());
        await station.Stop();
        await Shown(() => Says(w, "Verbindung unterbrochen"));
        Tap("Zur Liste");
        Check("Handy: Liste der Rechner", await Shown(() => Says(w, "Suche Klassen-PC") && Says(w, "Nicht verbunden") && Says(w, Either)));
        hand.BluetoothOff = true;
        Check("Handy: Suche bei ausgeschaltetem Bluetooth", await Shown(() => Says(w, PhoneOff) && !Says(w, Either)));
        Picture("h14 Suche dunkel");
        hand.BluetoothOff = false;
        Application.Current.RequestedThemeVariant = ThemeVariant.Light;

        // Zweiter Rechner: koppeln, antippen, nicht erreichbar
        Station Started()
        {
            var s = new Station(new Desk { Folder = desk.Folder, Office = desk.Office }, port: 47708, phone: IPAddress.Loopback);
            s.Start();
            return s;
        }
        var again = Started();
        await Shown(() => Says(w, "5 / 6"), 8);
        Tap("Mehr");
        Tap("Präsentation beenden");
        await Shown(() => Says(w, "6 Folien bereit"));
        Tap("Rechner wechseln oder koppeln");
        Check("Handy: Liste, während einer verbunden ist", await Shown(() => Says(w, "Verbunden über WLAN") && Says(w, "Zurück")) && !Says(w, "immer nur einen"));
        await NoAnswer("Weiteren Rechner koppeln");
        Tap("Zurück");
        Check("Handy: und wieder zurück", await Shown(() => Says(w, "6 Folien bereit")));
        var saved = hand.Pairings;
        var home = new Station(new Desk { Name = "Zuhause" }, port: 47708, phone: IPAddress.Loopback);
        home.Start();
        home.Computer.Pair();
        await Shown(() => home.Computer.Code is not null);
        hand.Code = home.Computer.Code;
        Tap("Rechner wechseln oder koppeln");
        await Shown(() => Says(w, "Weiteren Rechner koppeln"));
        Tap("Weiteren Rechner koppeln");
        await Shown(() => home.Computer.Asking is not null);
        home.Computer.Answer(home.Computer.Asking!, true);
        Check("Handy: zweiten gekoppelt, gleich bei ihm", await Shown(() => Says(w, "Keine Präsentation geöffnet") && Says(w, "Zuhause") && !Says(w, "Klassen-PC"), 8));
        home.Computer.Pair();
        await Shown(() => home.Computer.Code is not null);
        hand.Code = home.Computer.Code;
        Tap("Rechner wechseln oder koppeln");
        await Shown(() => Says(w, "Weiteren Rechner koppeln"));
        Tap("Weiteren Rechner koppeln");
        await Shown(() => home.Computer.Asking is not null);
        Check("Handy: beim Koppeln nur ein Ausgang", await Shown(() => Says(w, "Vergleiche die Zahl") && Says(w, "Abbrechen")) && !Says(w, "Zurück"));
        home.Computer.Answer(home.Computer.Asking!, true);
        Check("Handy: den verbundenen noch einmal gekoppelt, wieder bei ihm", await Shown(() => Says(w, "Keine Präsentation geöffnet") && !Says(w, "Weiteren Rechner koppeln")) && remote.Phone.Wanted is null);
        Tap("Rechner wechseln oder koppeln");
        Check("Handy: Liste mit zwei Rechnern", await Shown(() => Says(w, "Verbunden über WLAN") && Says(w, "Zum Wechseln tippen") && Says(w, "immer nur einen")));
        Picture("h16 Liste");
        Tap("Klassen-PC");
        SpinWait.SpinUntil(() => remote is { Online: true, Computer: "Klassen-PC", State: not null }, 8000);   // So lange steht die Oberfläche: Sie sieht nie, dass der Stand kurz fehlt.
        Check("Handy: antippen wechselt und schließt die Liste", await Shown(() => Says(w, "6 Folien bereit") && Says(w, "Klassen-PC") && !Says(w, "Zuhause"), 8));
        await home.Stop();
        await again.Stop();
        await Shown(() => Says(w, "unterbrochen"));
        Tap("Zur Liste");
        Check("Handy: vom Wechsel vorhin ist nichts übrig", await Shown(() => Says(w, "Suche Klassen-PC") && Says(w, "Nicht verbunden")) && !Says(w, "Nicht erreichbar"));
        again = Started();
        await Shown(() => Says(w, "6 Folien bereit"), 8);
        Tap("Rechner wechseln oder koppeln");
        await Shown(() => Says(w, "Verbunden über WLAN"));
        Tap("Klassen-PC");
        Check("Handy: den verbundenen antippen führt zurück", await Shown(() => Says(w, "6 Folien bereit")) && remote.Online);
        await again.Stop();
        await Shown(() => Says(w, "unterbrochen"));
        foreach (var (name, width, height) in new[] { ("quer", 750, 340), ("schmal", 360, 640) })
        {
            (w.Width, w.Height) = (width, height);
            Picture($"h20 Start {name}");
        }
        (w.Width, w.Height) = (390, 760);
        Tap("Rechner wechseln oder koppeln");
        await Shown(() => Says(w, "Suche Klassen-PC"));
        Tap("Klassen-PC");
        again = Started();
        Check("Handy: den verlorenen angetippt, es geht weiter, sobald er wieder da ist", await Shown(() => Says(w, "6 Folien bereit") && !Says(w, "Weiteren Rechner koppeln"), 8));
        remote.Phone.Patience = TimeSpan.FromSeconds(2);
        Tap("Rechner wechseln oder koppeln");
        await Shown(() => Says(w, "Zum Wechseln tippen"));
        Tap("Zuhause");
        var trying = await Shown(() => Says(w, "Verbinde …"));
        Picture("h17 Wechsel");
        Check("Handy: der andere ist aus: sagt es und bleibt verbunden", trying && await Shown(() => Says(w, "Nicht erreichbar") && Says(w, Either)) && Says(w, "Verbunden über WLAN"));
        Picture("h18 Nicht erreichbar");

        // „Zurück“ sagt einen angefangenen Wechsel ab. Sonst spränge es später doch noch weg.
        remote.Phone.Patience = TimeSpan.FromSeconds(20);
        Tap("Zuhause");
        await Shown(() => Says(w, "Verbinde …"));
        Tap("Zurück");
        Check("Handy: „Zurück“ bleibt beim jetzigen Rechner", await Shown(() => Says(w, "6 Folien bereit")) && remote.Phone.Wanted is null && remote.Online);
        Tap("Rechner wechseln oder koppeln");
        Check("Handy: frisch geöffnet, ohne alte Meldung", await Shown(() => Says(w, "Zum Wechseln tippen")) && !Says(w, "Nicht erreichbar"));

        // Rechner entfernen, zuerst den verbundenen
        Tap("Rechner entfernen");
        Check("Handy: Entfernen erst auf Wunsch", await Shown(() => Says(w, "neu koppelst") && !Says(w, "Weiteren Rechner koppeln") && !Says(w, "Zum Wechseln tippen")));
        Picture("h19 Entfernen");
        Tap("Zurück");
        Check("Handy: doch nicht entfernt, zurück zur Liste", await Shown(() => Says(w, "Weiteren Rechner koppeln")) && remote.Phone.Known.Count == 2);
        Tap("Rechner entfernen");
        Tap("Entfernen");
        Tap("Wirklich?");
        Check("Handy: den verbundenen Rechner entfernt", await Shown(() => Says(w, "Suche Zuhause") && !Says(w, "Klassen-PC") && !Says(w, "Zurück")) && remote.State is null && !remote.Online);
        Tap("Rechner entfernen");
        Tap("Entfernen");
        Tap("Wirklich?");
        Check("Handy: auch den letzten", await Shown(() => Says(w, "steuert PowerPoint")) && remote.Phone.Known.Count == 0);
        await again.Stop();
        await remote.Sleep();
        hand.Pairings = saved;   // für den Rest wieder gekoppelt
        remote = new Remote(hand, 47708);
        w.Content = new PhoneView(remote, hand);
        remote.Wake();

        // Demo
        await Shown(() => Says(w, "Suche Klassen-PC"));
        Tap("Ohne Rechner ausprobieren");
        Check("Handy: Demo", await Shown(() => Says(w, "Demo ohne Rechner") && Says(w, Demo.Title) && Says(w, "6 Folien bereit") && !Says(w, "Rechner wechseln oder koppeln")));
        Tap("Präsentation starten");
        await Shown(() => Says(w, "1 / 6"));
        Tap("Weiter");
        Check("Handy: Demo läuft", await Shown(() => Says(w, "2 / 6") && Drawn() == 2));
        Picture("h15 Demo");
        w.GetVisualDescendants().OfType<RadioButton>().First(t => t.Content as string == "Mitarbeit").IsChecked = true;
        await Shown(() => Says(w, "Hannes"));
        Tap("Hannes");
        Check("Handy: Demo mit Mitarbeit", await Shown(() => Says(w, "heute: 10 ×")));
        Tap("Beenden");
        Check("Handy: Demo beendet, sucht wieder", await Shown(() => Says(w, "Suche Klassen-PC") && remote.Phone.Findable));
        Tap("Rechner entfernen");
        Tap("Entfernen");
        Tap("Wirklich?");
        Check("Handy: vergessen", await Shown(() => remote.Phone.Known.Count == 0 && Says(w, "steuert PowerPoint")));
        await remote.Sleep();
        w.Close();

        int Drawn() => w.GetVisualDescendants().OfType<Image>().Count(i => i.IsEffectivelyVisible && i.Source is Bitmap);

        /// Der Code gilt, aber sein Rechner meldet sich nie. Dann soll gleich dastehen, was es dafür braucht.
        async Task NoAnswer(string button)
        {
            hand.Code = PairingCode.New().Text;
            Tap(button);
            Check($"Handy: „{button}“, niemand meldet sich", await Shown(() => Says(w, "Verbinde …") && Says(w, Either), 1));
            hand.BluetoothOff = true;
            Check($"Handy: „{button}“, Bluetooth ist aus", await Shown(() => Says(w, PhoneOff) && !Says(w, Either), 2));
            Picture($"h02 {button}");
            hand.BluetoothOff = false;
            Check($"Handy: „{button}“, Bluetooth ist wieder an", await Shown(() => Says(w, Either) && !Says(w, PhoneOff), 2));
            Tap("Abbrechen");
        }

        void Tap(string name)
        {
            Dispatcher.UIThread.RunJobs();
            var c = w.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is Button or MenuItem && c.IsEffectivelyVisible && (Avalonia.Automation.AutomationProperties.GetName(c) == name || c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == name)));
            if (c is null) { Check($"Handy: „{name}“ ist zu sehen", false); return; }
            var at = c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
            w.TouchEnd(w.TouchBegin(at), at);
            Dispatcher.UIThread.RunJobs();
        }

        async Task<bool> Shown(Func<bool> done, double seconds = 5)
        {
            for (var since = Stopwatch.GetTimestamp(); !done() && Stopwatch.GetElapsedTime(since).TotalSeconds < seconds;)
            {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }
            return done();
        }

        void Picture(string name)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            using var frame = w.CaptureRenderedFrame();
            frame!.Save(System.IO.Path.Combine(pictures, $"{name}.png"), new PngBitmapEncoderOptions());
        }
    }
}
