using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Net;

namespace Folienheld.Pruefung;

/// Bedient die echten Fenster mit nachgebildeter Maus und Tastatur und speichert Bilder davon neben dem Programm im Ordner „bilder“.
static partial class Checks
{
    static class Builder
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Blank>().UseSkia().UseHarfBuzz().WithInterFont().UseHeadless(new() { UseHeadlessDrawing = false }).With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
    }

    sealed class Blank : Application { public override void Initialize() => Look.Apply(this); }

    static async Task Windows()
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(Builder));   // nicht aufräumen: `Dispose` hängt
        await session.Dispatch(async () => { await UseWindows(); await UsePhone(); return 0; }, CancellationToken.None);
    }

    static async Task UseWindows()
    {
        var pictures = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "bilder")).FullName;
        using var github = new FakeGitHub(47731);
        github.Publish("99.0.0");
        await using var room = new Room(47707, updates: new(Folder(), _ => Task.FromResult(false), github.Address));
        var deck = room.Desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Desk.Office.Close(deck);
        room.Open();
        var icon = new WindowIcon(typeof(App).Assembly.GetManifestResourceStream("Folienheld.ico")!);
        ClassesWindow? classes = null;
        var quit = false;
        var main = new MainWindow(room.Station, icon, () => classes = new(room.Station.Book, icon), () => quit = true);
        room.Station.Changed += () => Dispatcher.UIThread.Post(() => { main.Refresh(); classes?.Refresh(); });
        main.Open();

        Check("Fenster: erster Start zeigt gleich den QR-Code", await Shown(() => main.GetVisualDescendants().OfType<QrCode>().Any(q => q.IsEffectivelyVisible && q.Text is not null)));
        Check("Fenster: beim Koppeln steht da, was es dafür braucht", Says(main, Either) && !Says(main, ComputerOff));
        Picture(main, "1 Willkommen");
        room.Desk.BluetoothOff = true;
        Check("Fenster: beim Koppeln ist Bluetooth aus", await Shown(() => Says(main, ComputerOff) && !Says(main, Either)));
        Picture(main, "1 Bluetooth aus");
        room.Desk.BluetoothOff = false;
        Check("Fenster: und wieder an", await Shown(() => Says(main, Either) && !Says(main, ComputerOff)));
        main.Leave();
        Check("Fenster: beim Koppeln bleibt es offen, auch wenn sich etwas davorschiebt", main.IsVisible);
        room.Phone.Scan(room.Station.Computer.Code!);
        Check("Fenster: fragt nach der Zahl", await Shown(() => room.Phone.Asking is { } a && Says(main, $"Zeigt dein Handy {a.Number}?")));
        Picture(main, "2 Zahl");
        Click(main, Named<Button>(main, "Ja, stimmt"));
        Check("Fenster: verbunden", await Shown(() => Says(main, "iPhone") && Says(main, "Verbunden über WLAN") && !Says(main, "Zeigt dein Handy")));
        Check("Fenster: keine Präsentation", await Shown(() => Says(main, "Keine Präsentation offen")));
        Picture(main, "3 Verbunden");
        Check("Fenster: nennt die Version", Says(main, $"Version {Updater.Mine.ToString(3)}"));
        Click(main, Named<HyperlinkButton>(main, "Lizenzen"));
        var licences = main.Licences!;
        Picture(licences, "10 Lizenzen");
        Check("Fenster: Lizenzen, gebaut wird nur, was man sieht", Says(licences, "Avalonia – MIT") && Says(licences, "QRCoder 1.") && licences.GetVisualDescendants().OfType<TextBlock>().Count() < 100);
        licences.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = new(0, 60000);
        Picture(licences, "11 Lizenztexte");
        licences.Close();
        foreach (var system in new[] { "Windows", "Mac", "iPhone", "Android" })
        {
            var all = Licence.In(system).ToArray();
            Check($"Lizenzen: {system}", all.Length > 5 && all[0].Name == "Folienheld" && all.All(l => l.Text.Length > 500) && (system == "Android" || !all.Any(l => $"{l.Name} {l.Packages}".Contains("Android"))), string.Join(", ", all.Select(l => l.Name)));
        }
        Click(main, Named<Button>(main, "Nach Updates suchen"));
        Check("Fenster: Update gefunden", await Shown(() => Says(main, "Version 99.0.0 ist da.") && Named<Button>(main, "Jetzt aktualisieren").IsEffectivelyEnabled));
        Picture(main, "3 Update");

        room.Desk.Office.Decks.Add(deck);
        room.Desk.Office.Active = deck;
        await Shown(() => room.Deck is not null);
        main.Leave();
        var hinted = main.TrayHint is not null;
        await room.Phone.Send(new StartShow());
        Check("Fenster: beginnt die Show, geht auch der Hinweis weg", hinted && await Shown(() => main.TrayHint is null));
        await room.Phone.Send(new EndShow());
        main.Open();
        await Shown(() => !Says(main, "Folie 1 von 4"));
        await room.Phone.Send(new StartShow());
        Check("Fenster: beginnt die Show, klappt es zu", await Shown(() => !main.IsVisible) && main.TrayHint is null);
        main.Open();
        await room.Phone.Send(new Next());
        await room.Phone.Send(new Next());
        Check("Fenster: zeigt die Folie", await Shown(() => Says(main, "Folie 2 von 4, Klick 1 von 2")));
        Check("Fenster: während der Show kein Update", Says(main, "Aktualisieren geht nach der Präsentation.") && !Named<Button>(main, "Jetzt aktualisieren").IsEffectivelyEnabled);
        Click(main, Named<RadioButton>(main, "Blau"));
        Check("Fenster: Farbe gewählt und gespeichert", room.Station.Settings.LaserColor == "Blau" && File.ReadAllText(Path.Combine(room.Desk.Folder, "einstellungen.json")).Contains("Blau"));
        Click(main, Named<CheckBox>(main, "Beim Anmelden starten"));
        Check("Fenster: Start beim Anmelden", room.Desk.StartsAtLogin);
        Picture(main, "4 Show");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Picture(main, "5 Show dunkel");
        main.Close();
        Check("Fenster: Schließen versteckt es nur, während der Show ohne Hinweis", !main.IsVisible && !quit && room.Station.Computer.Peer is not null && main.TrayHint is null);
        Dispatcher.UIThread.RunJobs();   // Das nachgebaute Fenster meldet erst jetzt, dass es nicht mehr vorn ist. Es ginge sonst gleich wieder zu.
        main.Show();
        Click(main, Named<Button>(main, "Beenden"));
        Check("Fenster: Beenden", quit);
        Application.Current.RequestedThemeVariant = ThemeVariant.Light;

        Click(main, Named<Button>(main, "Klassen und Mitarbeit …"));
        classes!.Show();
        Picture(classes, "6 Klassen leer");
        Click(classes, Named<Button>(classes, "Neue Klasse"));
        var book = room.Station.Book;
        Type(classes, Named<TextBox>(classes, "Name der Klasse"), "3B");
        string[] names = ["Anna", "Ben", "Clara", "", "David", "Emma", "Felix", "Greta", "", "Hannah", "Ida", "Jonas"];
        var seats = classes.GetVisualDescendants().OfType<TextBox>().Where(t => t.PlaceholderText == "frei").ToArray();
        for (var i = 0; i < names.Length; i++) if (names[i] != "") Type(classes, seats[i], names[i]);
        Check("Klassen: getippt und gespeichert", new Book(room.Desk.Folder).Plans is [{ Name: "3B" } p] && p.Seats[..12].SequenceEqual(names));
        Check("Klassen: kommen ans Handy", await Shown(() => room.Heard.OfType<Classes>().Last().Plans is [{ Name: "3B" } p] && p.Seats[11] == "Jonas"));
        foreach (var (student, count) in new[] { ("Ben", 1), ("Emma", 2), ("Jonas", 4) })
            for (var i = 0; i < count; i++) await room.Phone.Send(new Mark(book.Plans[0].Id, student, 1));
        Check("Klassen: Mitarbeit erscheint", await Shown(() => Says(classes, "~") && Says(classes, "+") && Says(classes, "++") && Says(classes, "10 Schüler, Mitarbeit aus 1 Stunde")));
        var rows = Named<NumericUpDown>(classes, "Reihen");
        rows.Value = 1;
        Check("Klassen: nicht kleiner als besetzt", rows.Value == 2 && book.Plans[0] is { Rows: 2, Cols: 6 } && book.Plans[0].Students().Length == 10);
        rows.Value = 4;
        Check("Klassen: größer", book.Plans[0] is { Rows: 4, Cols: 6 } && book.Plans[0].Seats[11] == "Jonas");
        Picture(classes, "7 Klassen");
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        Picture(classes, "8 Klassen dunkel");
        var delete = Named<Button>(classes, "Löschen");
        Click(classes, delete);
        Check("Klassen: Löschen fragt nach", book.Plans.Count == 1 && delete.Content as string == "Wirklich löschen?");
        Click(classes, delete);
        Check("Klassen: gelöscht", book.Plans.Count == 0);
        classes.Hide();

        // Ist das Handy nicht da, sagt das Fenster, woran es liegt und was man tun kann.
        using var end = new CancellationTokenSource();
        var other = new Computer("Zuhause", null, _ => { }, 47707) { Typed = IPAddress.Loopback };
        _ = other.Run(end.Token);
        other.Pair();
        await Shown(() => other.Code is not null);
        room.Phone.Scan(other.Code!);
        await Shown(() => other.Asking is not null);
        other.Answer(other.Asking!, true);
        room.Desk.BluetoothOff = true;
        Check("Fenster: Das Handy ist an einem anderen Rechner", await Shown(() => Says(main, "An einem anderen Rechner") && Says(main, "„Klassen-PC“ wählen")) && !Says(main, ComputerOff));
        Picture(main, "3 Woanders");
        await end.CancelAsync();
        Check("Fenster: wieder da", await Shown(() => Says(main, "Verbunden über WLAN") && !Says(main, "wählen")));
        await room.Phone.Stop();
        Check("Fenster: Die App am Handy ist zu, und Bluetooth ist aus", await Shown(() => Says(main, "Wird gesucht …") && Says(main, "Öffne Folienheld am Handy") && Says(main, ComputerOff)));
        Picture(main, "3 Suche ohne Bluetooth");
        room.Desk.BluetoothOff = false;
        Check("Fenster: eingeschaltet, der Hinweis ist weg", await Shown(() => Says(main, Either) && !Says(main, ComputerOff)));
        main.Hide();
        var later = Environment.TickCount64 + 1500;
        await Shown(() => Environment.TickCount64 > later);   // bis auch seine Uhr steht
        room.Desk.BluetoothOff = true;
        main.ShowActivated = false;   // Windows holt es nicht immer nach vorn
        main.Show();
        Check("Fenster: zugeklappt, ausgeschaltet, wieder aufgeklappt", await Shown(() => main.IsVisible && Says(main, ComputerOff)));
        room.Desk.BluetoothOff = false;
        Check("Fenster: eingeschaltet, während es offen ist", await Shown(() => main.IsVisible && Says(main, Either) && !Says(main, ComputerOff)));
        main.ShowActivated = true;
        Picture(main, "3 Suche");
        main.Quitting = true;
        classes.Close();
        main.Close();
        UseTray(Picture);

        async Task<bool> Shown(Func<bool> done)
        {
            for (var i = 0; i < 400 && !done(); i++)
            {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }
            return done();
        }

        void Picture(Window w, string name)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            using var frame = w.CaptureRenderedFrame();
            frame!.Save(Path.Combine(pictures, $"{name}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    /// Am PC steht die App nur neben der Uhr. Beim ersten Schließen sagt sie, wo.
    static void UseTray(Action<Window, string> picture)
    {
        var icon = new WindowIcon(typeof(App).Assembly.GetManifestResourceStream("Folienheld.ico")!);
        MainWindow Start(Desk on)
        {
            var window = new MainWindow(new Station(on, port: 47706), icon, () => { }, () => { });
            window.Show();
            return window;
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        var desk = new Desk();
        var settings = Path.Combine(desk.Folder, "einstellungen.json");
        File.WriteAllText(settings, """{"laserColor":"Blau","laserSize":1.5}""");   // von einer älteren Fassung
        var main = Start(desk);
        Check("Tray: kein Knopf in der Taskleiste, kein Verkleinern", main is { ShowInTaskbar: false, CanMinimize: false });
        main.Leave();   // jemand klickt daneben
        var hint = main.TrayHint;
        Check("Tray: ein Klick daneben klappt es zu, beim ersten Mal kommt der Hinweis", !main.IsVisible && hint is { IsVisible: true, ShowInTaskbar: false } && Says(hint, "unten rechts neben der Uhr"));
        picture(hint!, "9 Hinweis");
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        picture(hint!, "9 Hinweis dunkel");
        Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        var saved = File.ReadAllText(settings);
        Check("Tray: gemerkt, die alten Einstellungen bleiben", saved.Contains("true") && saved.Contains("Blau") && saved.Contains("1.5"), saved);
        Click(hint!, Named<Button>(hint!, "Verstanden"));
        Check("Tray: „Verstanden“ schließt ihn", !hint!.IsVisible && main.TrayHint is null);
        main.Show();
        main.Close();
        var again = main.TrayHint;
        main = Start(desk);   // neu gestartet
        main.Close();
        Check("Tray: danach nie wieder, auch nicht nach einem Neustart", !main.IsVisible && again is null && main.TrayHint is null);

        main = Start(new());
        main.Close();
        hint = main.TrayHint!;
        main.Show();
        Check("Tray: Fenster wieder offen, Hinweis weg", main.IsVisible && !hint.IsVisible && main.TrayHint is null);
        main = Start(new());
        main.Quitting = true;
        main.Close();
        Check("Tray: Beenden ohne Hinweis", main.TrayHint is null);
        main = Start(new() { Mac = true });
        Check("Fenster: wo sich die App nicht selbst aktualisiert, steht nur die Version", Says(main, $"Version {Updater.Mine.ToString(3)}") && !Says(main, "Nach Updates suchen"));
        main.Close();
        Check("Tray: am Mac ohne Hinweis", main is { IsVisible: false, TrayHint: null });

        // Der Klick aufs Symbol geht am offenen Fenster vorbei. Das klappt also zuerst zu, und dabei soll es bleiben.
        main.Show();
        main.Leave();
        main.Toggle();
        var closed = !main.IsVisible;
        Thread.Sleep(600);
        main.Toggle();
        var open = main.IsVisible;
        main.Toggle();
        Check("Tray: das Symbol klappt es abwechselnd auf und zu", closed && open && !main.IsVisible);
        Dispatcher.UIThread.RunJobs();
        main.Show();
        Dispatcher.UIThread.RunJobs();
        open = main.IsVisible;
        main.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Check("Tray: Esc klappt es zu", open && !main.IsVisible);
    }

    static bool Says(Window w, string text) => w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text) == true);

    static T Named<T>(Window w, string name) where T : Control =>
        w.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && (c is ContentControl { Content: string text } && text == name || Avalonia.Automation.AutomationProperties.GetName(c) == name));

    static void Click(Window w, Control c)
    {
        Dispatcher.UIThread.RunJobs();
        var at = c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), w) ?? throw new InvalidOperationException($"{c} liegt nicht im Fenster");
        w.MouseDown(at, MouseButton.Left);
        w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    static void Type(Window w, TextBox box, string text)
    {
        Click(w, box);
        box.SelectAll();
        w.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }
}
