using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
        await using var room = new Room(47707);
        var deck = room.Desk.Office!.Open("Planeten.pptx", @"C:\Schule\", Five());
        room.Desk.Office.Close(deck);
        room.Open();
        var icon = new WindowIcon(typeof(App).Assembly.GetManifestResourceStream("Folienheld.ico")!);
        ClassesWindow? classes = null;
        var quit = false;
        var main = new MainWindow(room.Station, icon, () => classes = new(room.Station.Book, icon), () => quit = true);
        room.Station.Changed += () => Dispatcher.UIThread.Post(() => { main.Refresh(); classes?.Refresh(); });
        main.Welcome();
        main.Show();

        Check("Fenster: erster Start zeigt gleich den QR-Code", await Shown(() => main.GetVisualDescendants().OfType<QrCode>().Any(q => q.IsEffectivelyVisible && q.Text is not null)));
        Picture(main, "1 Willkommen");
        room.Phone.Scan(room.Station.Computer.Code!);
        Check("Fenster: fragt nach der Zahl", await Shown(() => room.Phone.Asking is { } a && Says(main, $"Zeigt dein Handy {a.Number}?")));
        Picture(main, "2 Zahl");
        Click(main, Named<Button>(main, "Ja, stimmt"));
        Check("Fenster: verbunden", await Shown(() => Says(main, "iPhone") && Says(main, "Verbunden über WLAN") && !Says(main, "Zeigt dein Handy")));
        Check("Fenster: keine Präsentation", await Shown(() => Says(main, "Keine Präsentation offen")));
        Picture(main, "3 Verbunden");

        room.Desk.Office.Decks.Add(deck);
        room.Desk.Office.Active = deck;
        await Shown(() => room.Deck is not null);
        await room.Phone.Send(new StartShow());
        await room.Phone.Send(new Next());
        await room.Phone.Send(new Next());
        Check("Fenster: zeigt die Folie", await Shown(() => Says(main, "Folie 2 von 4, Klick 1 von 2")));
        Click(main, Named<RadioButton>(main, "Blau"));
        Check("Fenster: Farbe gewählt und gespeichert", room.Station.Settings.LaserColor == "Blau" && File.ReadAllText(Path.Combine(room.Desk.Folder, "einstellungen.json")).Contains("Blau"));
        Click(main, Named<CheckBox>(main, "Beim Anmelden automatisch starten"));
        Check("Fenster: Start beim Anmelden", room.Desk.StartsAtLogin);
        Picture(main, "4 Show");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Picture(main, "5 Show dunkel");
        main.Close();
        Check("Fenster: Schließen versteckt es nur", !main.IsVisible && !quit && room.Station.Computer.Peer is not null);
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
        main.Quitting = true;
        classes.Close();
        main.Close();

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
