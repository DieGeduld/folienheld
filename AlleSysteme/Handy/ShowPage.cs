using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using static Folienheld.Look;

namespace Folienheld;

/// Verbunden: Start, laufende Präsentation oder Mitarbeit. Reißt die Verbindung ab, bleibt der letzte Stand stehen, nur Befehle gehen dann nicht.
sealed class ShowPage : UserControl
{
    readonly Remote remote;
    readonly TextBlock lost = Text(size: 15), problem = Text(size: 15);
    readonly Border offline, demo, trouble, tabs;
    readonly StartPage start;
    readonly PresentPage present;
    readonly SeatsView seats;
    readonly SlidesPage slides;
    bool rating;

    public ShowPage(Remote remote, IHandset handset, Action list)
    {
        this.remote = remote;
        const string orange = "#26FF9500", blue = "#260088FF";
        offline = Notice(orange, lost, "Zur Liste", remote.Leave);
        trouble = Notice(orange, problem);
        demo = Notice(blue, Text("Demo ohne Rechner", 15), "Beenden", remote.EndDemo);
        tabs = Parts.Tabs(["Folien", "Mitarbeit"], i => { rating = i == 1; Refresh(); });
        start = new(remote, list);
        present = new(remote, handset.Tap, () => Overview(true));
        seats = new(remote, handset.Tap);
        slides = new(remote, () => Overview(false));
        var head = new StackPanel { Spacing = 8, Children = { offline, demo, trouble, tabs } };
        DockPanel.SetDock(head, Dock.Top);
        Content = new Panel { Children = { new DockPanel { Margin = new(16, 8), Children = { head, new Panel { Margin = new(0, 8, 0, 0), Children = { start, present, seats } } } }, slides } };
    }

    static Border Notice(string color, TextBlock text, string? action = null, Action? act = null) => new()
    {
        CornerRadius = new(8), Padding = new(14, action is null ? 10 : 0), Background = new SolidColorBrush(Color.Parse(color)),
        Child = action is null ? text : Row(text, Parts.Plain(Text(action, 15, FontWeight.SemiBold, "Link"), act!))
    };

    void Overview(bool open)
    {
        slides.Show(open);
        remote.Overview = open;
    }

    /// Die Zurück-Geste von Android. false: Hier geht es nicht weiter zurück. Während einer Präsentation verlässt sie die App nicht: Zu leicht streift man den Rand.
    public bool GoBack()
    {
        if (slides.IsVisible) Overview(false);
        else return remote.State?.Phase == Phase.Showing;
        return true;
    }

    public void Refresh()
    {
        if (remote.State is not { } state) return;
        offline.IsVisible = !remote.Online;
        lost.Text = remote.TooOld ?? "Verbindung unterbrochen, verbinde neu\u00A0…";
        demo.IsVisible = remote.InDemo;
        trouble.IsVisible = remote.Problem != "";
        problem.Text = remote.Problem;
        tabs.IsVisible = remote.Class is not null;

        var showing = state.Phase == Phase.Showing;
        seats.IsVisible = rating && remote.Class is not null;
        present.IsVisible = showing && !seats.IsVisible;
        start.IsVisible = !showing && !seats.IsVisible;
        present.Refresh(state);
        if (seats.IsVisible) seats.Refresh(state);
        if (start.IsVisible) start.Refresh(state);
        if (!showing && slides.IsVisible) Overview(false);
        slides.Refresh(state);
    }
}

/// Verbunden, aber es läuft noch keine Show
sealed class StartPage : UserControl
{
    readonly Remote remote;
    readonly TextBlock computer = Text(size: 15, color: "Quiet"), title = Text(size: 22, weight: FontWeight.SemiBold), status = Text(size: 15, color: "Quiet");
    readonly ComboBox open = new() { MinHeight = 48, FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center };
    readonly ProgressBar loading = new() { Width = 240, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Button other, go;
    string[]? offered;
    bool filling;

    public StartPage(Remote remote, Action choose)
    {
        this.remote = remote;
        title.TextAlignment = status.TextAlignment = TextAlignment.Center;
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { Parts.Icon(Parts.Laptop, 20, 1.8, "Quiet"), computer } };
        go = Parts.Round("Präsentation starten", () => remote.Send(new StartShow()), main: true);
        other = Parts.Round("Rechner wechseln oder koppeln", choose);
        go.HorizontalAlignment = other.HorizontalAlignment = HorizontalAlignment.Center;
        other.FontSize = 17;   // sonst zu breit für Handys mit 360 Punkten
        open.Named("Präsentation");
        open.SelectionChanged += (_, _) => { if (!filling && open.SelectedItem is ComboBoxItem { Tag: string name }) remote.Send(new Choose(name)); };
        // Quer am kleinen Handy passt mit Hinweis und Umschalter nicht alles übereinander, dort wird gescrollt.
        Content = new ScrollViewer { Content = new StackPanel { Spacing = 16, MaxWidth = 480, VerticalAlignment = VerticalAlignment.Center, Children = { name, title, open, status, loading, go, other } } };
    }

    public void Refresh(State state)
    {
        var editing = state.Phase == Phase.Editing;
        computer.Text = remote.Computer;
        other.IsVisible = !remote.InDemo;   // Dort führt „Beenden“ zurück.
        open.IsVisible = editing && state.Open?.Length > 1;
        title.Say(state.Phase switch { Phase.NoPowerPoint => "PowerPoint läuft nicht", Phase.NoPresentation => "Keine Präsentation geöffnet", _ => open.IsVisible ? null : state.Title });
        var (done, total) = remote.Loading;
        status.Say(!editing ? null : state.Preparing ? "Der Rechner liest die Folien …" : remote.Deck is not { } deck ? null : done < total ? "Folien laden …" : $"{Slides(deck.Count)} bereit");
        loading.IsVisible = editing && done < total;
        (loading.Maximum, loading.Value) = (Math.Max(1, total), done);
        go.IsVisible = editing;
        go.IsEnabled = open.IsEnabled = remote.Online;

        string[] now = [.. state.Open ?? [], state.Title];
        if (offered is not null && now.SequenceEqual(offered)) return;
        (offered, filling) = (now, true);
        open.ItemsSource = (state.Open ?? []).Select(name => new ComboBoxItem { Content = name, Tag = name, MinHeight = 44 }).ToArray();
        open.SelectedIndex = Array.IndexOf(state.Open ?? [], state.Title);
        filling = false;
    }
}

/// Die laufende Präsentation: Folie mit Laserpointer, nächste Folie, Notizen und die zwei großen Knöpfe
sealed class PresentPage : UserControl
{
    readonly Remote remote;
    readonly TextBlock position = Text(size: 22, weight: FontWeight.Bold), step = Text(size: 13, color: "Quiet"), clock = Text(size: 17), notes = Text();
    readonly SlideView current = new(), next = new(900);
    readonly Border end, dark;
    readonly LaserPad pad;
    readonly MenuItem black;
    readonly Button more;
    readonly ScrollViewer reading;
    readonly Grid stage, header, side, words, turn;
    readonly StackPanel preview;
    bool? wide;
    State shown = new(Phase.Showing);

    public PresentPage(Remote remote, Action tap, Action overview)
    {
        this.remote = remote;
        clock.FontFeatures = [FontFeature.Parse("tnum")];   // gleich breite Ziffern, sonst wackelt die Uhr
        MenuItem Item(string text, Action act)
        {
            var item = new MenuItem { Header = text, MinHeight = 44, FontSize = 17 };
            item.Click += (_, _) => act();
            return item;
        }
        black = Item("", () => remote.Send(new Black(!shown.Black)));
        more = Parts.Plain(Parts.Icon(Parts.More, 28, 1.8, "Link"), () => { }).Named("Mehr");
        more.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Items = { black, Item("Folienübersicht", overview), Item("Timer zurücksetzen", remote.RestartClock), Item("Präsentation beenden", () => remote.Send(new EndShow())) }
        };
        header = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 8,
            Children = { position, step.At(0, 1), Parts.Plain(clock, remote.RestartClock).Named("Timer zurücksetzen").At(0, 2), more.At(0, 3) }
        };

        var label = new TextBlock { Text = "Schwarz", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dark = new Border { Background = Brushes.Black, CornerRadius = new(6), IsHitTestVisible = false, Child = label };
        pad = new(remote, tap, new Panel { Children = { current, dark } }) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };

        var over = Text("Ende", 13);
        over.HorizontalAlignment = HorizontalAlignment.Center;
        end = new Border { MinHeight = 50, CornerRadius = new(6), Child = over }.Tint(Border.BackgroundProperty, "Seat");
        preview = new StackPanel { Spacing = 2, Children = { Text("Nächste", 12, color: "Quiet"), next, end } };

        reading = new ScrollViewer { Content = notes };
        notes.VerticalAlignment = VerticalAlignment.Top;
        Button Size(string text, double by, string name) => Parts.Small(text, () => remote.NotesSize += by).Named(name);
        words = new Grid
        {
            RowDefinitions = new("*,Auto"), RowSpacing = 4,
            Children = { reading, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { Size("A−", -2, "Notizen kleiner"), Size("A+", 2, "Notizen größer") } }.At(1) }
        };

        side = new Grid { ColumnSpacing = 10, RowSpacing = 10, Children = { preview, words } };
        turn = Parts.Turn(remote, main: true);
        Content = stage = new Grid { ColumnSpacing = 16, RowSpacing = 10, Children = { header, pad, side, turn } };
        SizeChanged += (_, e) => Fit(e.NewSize);
    }

    /// Im Querformat stehen nächste Folie und Notizen rechts, sonst unter der Folie.
    void Fit(Size size)
    {
        var now = size.Width > size.Height * 1.2;
        pad.MaxHeight = Math.Max(80, now ? size.Height - 44 - 80 - 30 : size.Height * 0.6);   // damit auch bei hohen Folien Platz für Knöpfe und Notizen bleibt
        if (now == wide) return;
        wide = now;
        stage.ColumnDefinitions = new(now ? "68*,32*" : "*");
        stage.RowDefinitions = new(now ? "Auto,Auto,80,*" : "Auto,Auto,*,96");
        pad.At(1);
        side.At(now ? 0 : 2, now ? 1 : 0, now ? 4 : 1);
        turn.At(now ? 2 : 3);
        side.ColumnDefinitions = new(now ? "*" : "130,*");
        side.RowDefinitions = new(now ? "Auto,*" : "*");
        words.At(now ? 1 : 0, now ? 0 : 1);
    }

    public void Refresh(State state)
    {
        if (!IsVisible || !remote.Online) pad.Release();
        if (!IsVisible) return;
        pad.IsEnabled = turn.IsEnabled = more.IsEnabled = remote.Online;   // Notizen lesen geht weiter.
        position.Text = $"{state.Slide} / {state.Count}";
        step.Say(state.Steps > 0 ? $"Aufbau {state.Step}/{state.Steps}" : null);
        var since = System.Diagnostics.Stopwatch.GetElapsedTime(remote.ShowSince);
        clock.Text = $"{(int)since.TotalMinutes}:{since.Seconds:00}";
        black.Header = state.Black ? "Bild wieder an" : "Bildschirm schwarz";
        dark.IsVisible = state.Black;
        current.Show(remote, state.Slide);
        next.IsVisible = state.Slide < state.Count;
        end.IsVisible = !next.IsVisible;
        if (next.IsVisible) next.Show(remote, state.Slide + 1);

        notes.FontSize = remote.NotesSize;
        notes.Text = remote.Deck is not { } deck ? "" : deck.Notes.ElementAtOrDefault(state.Slide - 1) is { Length: > 0 } text ? text : "Keine Notizen";
        if (state.Slide != shown.Slide) reading.Offset = default;
        shown = state;
    }
}

/// Alle Folien auf einen Blick. Antippen springt dorthin.
sealed class SlidesPage : UserControl
{
    readonly Remote remote;
    readonly Action close;
    readonly UniformGrid grid = new() { ColumnSpacing = 12, RowSpacing = 12, VerticalAlignment = VerticalAlignment.Top };
    readonly List<(Button Tile, SlideView Slide, Border Frame)> all = [];
    State shown = new(Phase.Showing);

    public SlidesPage(Remote remote, Action close)
    {
        (this.remote, this.close) = (remote, close);
        IsVisible = false;
        this.Tint(BackgroundProperty, "Sheet");
        var head = Row(Text("Folien", 22, FontWeight.Bold), Parts.Plain(Text("Fertig", 17, FontWeight.SemiBold, "Link"), close));
        DockPanel.SetDock(head, Dock.Top);
        Content = new DockPanel { Margin = new(16, 8), Children = { head, new ScrollViewer { Content = grid } } };
        SizeChanged += (_, e) => grid.Columns = Math.Max(2, (int)((e.NewSize.Width - 32 + 12) / 162));
    }

    public void Show(bool open)
    {
        IsVisible = open;
        all.Clear();
        grid.Children.Clear();   // gibt auch die Bilder frei
        if (!open) return;
        // ponytail: baut alle Kacheln auf einmal. Bei mehreren hundert Folien nur die sichtbaren.
        for (var i = 1; i <= shown.Count; i++)
        {
            var n = i;
            var slide = new SlideView(500);
            var frame = new Border { CornerRadius = new(9), BorderThickness = new(3), Child = slide };
            var number = Text($"{n}", 13);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            var tile = Parts.Plain(new StackPanel { Spacing = 2, Children = { frame, number } }, () => { remote.Send(new GoTo(n)); close(); }).Named($"Folie {n}");
            tile.Padding = new(0);
            all.Add((tile, slide, frame));
            grid.Children.Add(tile);
        }
        Refresh(shown);
        if (all.ElementAtOrDefault(shown.Slide - 1).Tile is { } now) Avalonia.Threading.Dispatcher.UIThread.Post(now.BringIntoView, Avalonia.Threading.DispatcherPriority.Background);
    }

    public void Refresh(State state)
    {
        shown = state;
        if (!IsVisible) return;
        if (all.Count != state.Count) { Show(true); return; }   // Am Rechner kam eine andere Präsentation dran.
        foreach (var (i, (tile, slide, frame)) in all.Index())
        {
            tile.IsEnabled = remote.Online;
            slide.Show(remote, i + 1);
            frame.Tint(Border.BorderBrushProperty, i + 1 == state.Slide ? "Blue" : "Sheet");
        }
    }
}
