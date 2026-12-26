using System.Runtime.InteropServices;
using System.Text;

namespace Folienheld.Pruefung;

// PowerPoint zum Prüfen: dieselben Namen wie das echte und dieselben Eigenheiten, wie am 24. und 25.12.2026 am Windows-Laptop gemessen
// (Prototype/AlleSysteme/Windows). Über COM erreichbar, damit unter Windows auch der Weg dorthin geprüft ist.

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakePowerPoint
{
    internal readonly List<FakeDeck> Decks = [];
    internal readonly List<FakeShow> Shows = [];
    internal readonly List<object> Locked = [];
    internal FakeDeck? Active;
    /// So oft lehnt es noch ab, wie bei einem offenen Dialog.
    internal volatile int Refusals;
    internal volatile int Calls;

    public object Presentations
    {
        get
        {
            Calls++;
            if (Refusals > 0)
            {
                Refusals--;
                throw new COMException("Aufruf wurde durch Aufgerufenen abgelehnt.", unchecked((int)0x80010001));
            }
            return new FakeObjects(Decks);
        }
    }
    public object Windows => new FakeObjects(Decks);
    public object ProtectedViewWindows => new FakeObjects(Locked);
    public object SlideShowWindows => new FakeObjects(Shows);
    public object ActivePresentation => Active ?? throw new COMException("Application.ActivePresentation : Es gibt keine aktive Präsentation.", unchecked((int)0x80048240));

    internal FakeDeck Open(string name, string folder, params FakeSlide[] slides)
    {
        var deck = new FakeDeck(this, name, folder, slides);
        Decks.Add(deck);
        return Active = deck;
    }

    internal void Close(FakeDeck deck)
    {
        Shows.RemoveAll(s => s.Presentation == deck);
        Decks.Remove(deck);
        if (Active == deck) Active = Decks.LastOrDefault();
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeObjects(IEnumerable<object> items)
{
    readonly object[] all = [.. items];
    public int Count => all.Length;
    public object Item(int index) => all[index - 1];
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeDeck(FakePowerPoint app, string name, string folder, FakeSlide[] slides)
{
    internal readonly FakePowerPoint App = app;
    internal readonly List<FakeSlide> All = [.. slides];
    internal DateTime? LastSave = folder == "" ? null : new(2026, 12, 25, 8, 0, 0);
    /// -1, oder 0 wenn etwas nicht gespeichert ist
    public int Saved { get; internal set; } = folder == "" ? 0 : -1;
    public string Name => name;
    public string FullName => folder == "" ? name : folder + name;
    public object Slides => new FakeObjects(All.Select((s, i) => { s.SlideIndex = i + 1; return s; }));
    public object SlideShowSettings => new FakeStarter(this);
    public object PageSetup => new FakePage();
    public object BuiltInDocumentProperties => new FakeProperties(this);
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakePage { public float SlideWidth => 960; public float SlideHeight => 540; }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeProperties(FakeDeck deck) { public object Item(string name) => name == "Last Save Time" ? new FakeProperty(deck) : throw new COMException("unbekannt", unchecked((int)0x80070057)); }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeProperty(FakeDeck deck) { public object Value => deck.LastSave ?? throw new COMException("Unbekannter Fehler", unchecked((int)0x80004005)); }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeStarter(FakeDeck deck)
{
    public object Run()
    {
        var show = new FakeShow(deck);
        deck.App.Shows.Add(show);
        return show;
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeSlide(string? notes = null, bool hidden = false, int clicks = 0)
{
    internal readonly int Clicks = clicks;
    internal bool Away = hidden;
    internal string? Notes = notes;
    /// Steht nur am Mac im Bild, siehe `FakeScript`.
    internal string Title = "";
    /// Ein echtes JPEG statt eines Textes, der nur sagt, was verlangt war
    internal Func<int, int, byte[]>? Draw;
    public int SlideIndex { get; internal set; }
    public object SlideShowTransition => new FakeTransition(this);
    public int HasNotesPage => Notes is null ? 0 : -1;
    /// Das echte legt die Seite beim Lesen an, das wollen wir vermeiden.
    public object NotesPage => Notes is null ? throw new InvalidOperationException("Notizseite angelegt") : new FakeNotes(Notes);

    public void Export(string path, string filter, int width, int height) => File.WriteAllBytes(path, Draw?.Invoke(width, height) ?? Encoding.UTF8.GetBytes($"{filter} {SlideIndex} {width}x{height}"));
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeTransition(FakeSlide slide) { public int Hidden => slide.Away ? -1 : 0; }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeNotes(string text) { public object Shapes => new FakeObjects([new FakeShape(14, 1, "Folienbild"), new FakeShape(17, 0, "Textfeld"), new FakeShape(14, 2, text)]); }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeShape(int type, int placeholder, string text)
{
    public int Type => type;
    public object PlaceholderFormat => type == 14 ? new FakePlaceholder(placeholder) : throw new COMException("kein Platzhalter", unchecked((int)0x80048240));
    public object TextFrame => new FakeFrame(text);
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakePlaceholder(int type) { public int Type => type; }
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeFrame(string text) { public object TextRange => new FakeText(text); }
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeText(string text) { public string Text => text; }

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeShow(FakeDeck deck)
{
    readonly FakeView view = new(deck);
    public object Presentation => deck;
    public object View => view;
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakeView(FakeDeck deck)
{
    int slide = 1 + deck.All.FindIndex(s => !s.Away), click, state = 1;

    /// 1 läuft, 3 schwarz, 5 am Ende
    public int State { get => state; set => state = value; }
    public object Slide => state == 5 ? throw new COMException("View.Slide : Keine Folie", unchecked((int)0x80048240)) : new FakePosition(slide);
    public int GetClickIndex() => click;
    public int GetClickCount() => deck.All[slide - 1].Clicks;

    public void Next()
    {
        if (state == 5) { Exit(); return; }
        state = 1;
        if (click < GetClickCount()) { click++; return; }
        var next = deck.All.FindIndex(slide, s => !s.Away);   // ausgeblendete überspringen
        if (next < 0) state = 5;
        else (slide, click) = (next + 1, 0);
    }

    public void Previous()
    {
        if (state == 5) { state = 1; return; }
        state = 1;
        if (click > 0) { click--; return; }
        var before = slide < 2 ? -1 : deck.All.FindLastIndex(slide - 2, s => !s.Away);
        if (before >= 0) (slide, click) = (before + 1, deck.All[before].Clicks);
    }

    public void GotoSlide(int number) => (slide, click, state) = (number, 0, 1);   // hebt auch Schwarz auf
    public void Exit() => deck.App.Shows.RemoveAll(s => s.View == this);
}

[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class FakePosition(int index) { public int SlideIndex => index; }
