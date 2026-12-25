using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using static Folienheld.Look;

namespace Folienheld;

/// Klassen anlegen, Sitzplan eintippen oder aus einer Tabelle laden, Mitarbeit speichern. Jede Änderung gilt sofort.
sealed class ClassesWindow : Window
{
    readonly Book book;
    readonly ListBox list = new() { Background = Brushes.Transparent };
    readonly ContentControl page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly TextBlock trouble = Text(size: 13, color: "Warn");
    readonly List<(Border Tile, TextBlock Mark)> seats = [];   // in der Reihenfolge des Sitzplans
    SeatingPlan? plan;
    TextBlock? summary;
    string? notice;   // was beim Laden oder Speichern einer Tabelle nicht geklappt hat
    string listed = "";
    bool filling;

    public ClassesWindow(Book book, WindowIcon icon)
    {
        this.book = book;
        Title = "Klassen und Mitarbeit – Folienheld";
        Icon = icon;
        (Width, Height, MinWidth, MinHeight) = (980, 660, 640, 420);
        this.Tint(BackgroundProperty, "Page");

        var buttons = new StackPanel { Spacing = 6, Children = { Look.Button("Neue Klasse", () => Add(Seating.New("Neue Klasse"))), Look.Button("Aus Tabelle (CSV) …", () => _ = Import()) } };
        foreach (var b in buttons.Children) b.HorizontalAlignment = HorizontalAlignment.Stretch;
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(trouble, Dock.Top);
        var side = new Border { Width = 210, Padding = new(12), Child = new DockPanel { Children = { buttons, list } } }.Tint(Border.BackgroundProperty, "Card");
        DockPanel.SetDock(side, Dock.Left);
        trouble.Margin = new(16, 12, 16, 0);
        Content = new DockPanel { Children = { side, trouble, new Border { Padding = new(20, 16), Child = page } } };

        list.SelectionChanged += (_, _) => { if (!filling) Open((list.SelectedItem as ListBoxItem)?.Tag as string); };
        Open(book.Plans.FirstOrDefault()?.Id);
    }

    void Add(SeatingPlan added)
    {
        book.Put(added);
        Open(added.Id);
    }

    void Tell(string? text)
    {
        notice = text;
        Refresh();
    }

    async Task Import()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Sitzplan aus einer Tabelle", FileTypeFilter = [new("Tabelle als CSV") { Patterns = ["*.csv", "*.txt"] }] });
        if (files is not [var file]) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var data = new MemoryStream();
            await stream.CopyToAsync(data);
            Add(Seating.FromCsv(System.IO.Path.GetFileNameWithoutExtension(file.Name), data.ToArray(), out var lost));
            if (lost > 0) Tell($"Ein Sitzplan hat höchstens {Seating.Most} Reihen mit {Seating.Most} Plätzen. {lost} {(lost == 1 ? "Name" : "Namen")} aus der Tabelle {(lost == 1 ? "fehlt" : "fehlen")} deshalb.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Die Tabelle ließ sich nicht lesen: {e.Message}"); }   // meist ist sie noch in Excel offen
    }

    async Task Export(SeatingPlan from)
    {
        var name = string.Concat($"Mitarbeit {from.Name} {Book.Today}".Split(System.IO.Path.GetInvalidFileNameChars()));
        var file = await StorageProvider.SaveFilePickerAsync(new() { Title = "Mitarbeit speichern", SuggestedFileName = name, DefaultExtension = "csv", FileTypeChoices = [new("Tabelle für Excel (CSV)") { Patterns = ["*.csv"] }] });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(book.Export(from.Id)));
            Tell(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Die Mitarbeit ist nicht gespeichert: {e.Message}"); }
    }

    void Open(string? id)
    {
        plan = book.Plans.FirstOrDefault(p => p.Id == id);
        page.Content = plan is null
            ? Text("Links eine Klasse wählen oder eine neue anlegen.\n\nHast du den Sitzplan schon in Excel? Dann speichere ihn dort als CSV und lade ihn mit „Aus Tabelle (CSV) …“. Jede Zelle ist ein Platz, die Tafel ist unten.", color: "Quiet")
            : Editor(plan);
        Tell(null);
    }

    void Change(SeatingPlan changed)
    {
        plan = changed;
        book.Put(changed);
        Refresh();
    }

    Control Editor(SeatingPlan p)
    {
        var name = new TextBox { Text = p.Name, FontSize = 20, FontWeight = FontWeight.SemiBold, MaxLength = 40, PlaceholderText = "Name der Klasse" }.Named("Name der Klasse");
        name.TextChanged += (_, _) => { if (name.Text != plan!.Name) Change(plan with { Name = name.Text ?? "" }); };

        var delete = Look.Button("Löschen", () => { });
        delete.Click += (_, _) =>
        {
            if (delete.Classes.Contains("accent")) { book.Delete(p.Id); Open(book.Plans.FirstOrDefault()?.Id); return; }
            // Erst beim zweiten Klick, denn mit der Klasse verschwindet auch die ganze Mitarbeit.
            delete.Content = "Wirklich löschen?";
            delete.Classes.Add("accent");
            DispatcherTimer.RunOnce(() => { delete.Content = "Löschen"; delete.Classes.Remove("accent"); }, TimeSpan.FromSeconds(4));
        };
        var export = Look.Button("Mitarbeit speichern …", () => _ = Export(plan!));
        var head = Row(name, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { export, delete } });

        var grid = new Border { Padding = new(14) };
        var rows = Count("Reihen", p.Rows);
        var cols = Count("Plätze je Reihe", p.Cols);
        void Limit()
        {
            var needed = plan!.Needed();   // kleiner nur, solange dabei kein Name verloren geht
            (rows.Minimum, cols.Minimum) = (needed.Rows, needed.Cols);
        }
        void Fill()
        {
            Limit();
            grid.Child = Seats(Limit);
        }
        void Resize()
        {
            var (r, c) = ((int)(rows.Value ?? plan!.Rows), (int)(cols.Value ?? plan!.Cols));
            if (r == plan!.Rows && c == plan.Cols) return;
            Change(plan.Resize(r, c));
            (rows.Value, cols.Value) = (plan.Rows, plan.Cols);
            Fill();
            Refresh();
        }
        rows.ValueChanged += (_, _) => Resize();
        cols.ValueChanged += (_, _) => Resize();
        summary = Text(size: 13, color: "Quiet");
        var size = Row(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Text("Reihen"), rows, new Border { Width = 8 }, Text("Plätze je Reihe"), cols } }, summary);
        Fill();

        foreach (var c in new Control[] { head, size }) DockPanel.SetDock(c, Dock.Top);
        size.Margin = new(0, 12);
        return new DockPanel { Children = { head, size, new Border { CornerRadius = new(12), ClipToBounds = true, Child = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = grid } }.Tint(Border.BackgroundProperty, "Card") } };

        static NumericUpDown Count(string label, int value) => new NumericUpDown { Value = value, Minimum = 1, Maximum = Seating.Most, Increment = 1, ClipValueToMinMax = true, FormatString = "0", Width = 120 }.Named(label);
    }

    Control Seats(Action named)
    {
        seats.Clear();
        var (rows, cols) = (plan!.Rows, plan.Cols);
        var room = new UniformGrid { Rows = rows, Columns = cols, RowSpacing = 6, ColumnSpacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < rows * cols; i++)
        {
            var seat = i;
            var mark = Text(size: 15, weight: FontWeight.Bold);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.MinHeight = 20;
            var name = new TextBox { Text = plan.Seats[i], PlaceholderText = "frei", MaxLength = 40, MinWidth = 0, TextAlignment = TextAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, BorderThickness = new(0) }.Named($"Reihe {rows - i / cols} von vorn, Platz {i % cols + 1}");
            var tile = new Border { Width = 110, CornerRadius = new(8), Padding = new(5, 5, 5, 2), Child = new StackPanel { Spacing = 1, Children = { name, mark } } }.Tint(Border.BackgroundProperty, "Seat");
            name.TextChanged += (_, _) =>
            {
                var text = (name.Text ?? "").Trim();
                if (text == plan.Seats[seat]) return;
                var changed = plan.Seats.ToArray();
                changed[seat] = text;
                Change(plan with { Seats = changed });
                named();
            };
            seats.Add((tile, mark));
            room.Children.Add(tile);
        }
        var board = new Border { CornerRadius = new(10), Padding = new(48, 4), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 12, 0, 0), Child = Text("Tafel", 12, color: "Quiet") }.Tint(Border.BackgroundProperty, "Line");
        return new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { room, board } };
    }

    /// Zeigt den neuesten Stand, ohne den Cursor aus dem Feld zu nehmen, in dem gerade jemand tippt.
    public void Refresh()
    {
        (trouble.Text, trouble.IsVisible) = (notice ?? book.Trouble, (notice ?? book.Trouble) is not null);
        var plans = book.Plans;
        var names = string.Join('\n', plans.Select(p => $"{p.Id} {p.Name}").Append(plan?.Id));
        if (names != listed)   // sonst verlöre die Liste bei jeder Folie den Fokus
        {
            (listed, filling) = (names, true);
            list.ItemsSource = plans.Select(p => new ListBoxItem { Content = p.Name == "" ? "Ohne Namen" : p.Name, Tag = p.Id }).ToArray();
            list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag as string == plan?.Id);
            filling = false;
        }
        if (plan is null || summary is null) return;
        int students = plan.Students().Length, lessons = book.Lessons(plan.Id);
        summary.Text = $"{students} Schüler, Mitarbeit aus {lessons} {(lessons == 1 ? "Stunde" : "Stunden")}";
        var today = book.Classes.Today.GetValueOrDefault(plan.Id) ?? [];
        foreach (var ((tile, mark), student) in seats.Zip(plan.Seats))
        {
            var count = today.GetValueOrDefault(student);
            mark.Text = Book.Symbol(count);
            tile.Tint(Border.BackgroundProperty, count switch { < 1 => "Seat", 1 => "One", 2 => "Two", _ => "Three" });
        }
    }
}
