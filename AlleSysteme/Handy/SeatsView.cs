using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Folienheld.Look;

namespace Folienheld;

/// Sitzplan aus Sicht der Lehrkraft, die Tafel ist unten. Tippen zählt eine Meldung, doppelt tippen nimmt sie zurück.
/// Läuft eine Präsentation, kann man hier auch weiterblättern.
sealed class SeatsView : UserControl
{
    /// So lange wartet ein Tippen, ob noch eines kommt. Sonst zählte jedes doppelte zuerst als Meldung.
    static readonly TimeSpan Twice = TimeSpan.FromMilliseconds(300);

    readonly Remote remote;
    readonly Action tap;
    readonly ComboBox classes = new() { FontSize = 19, MinHeight = 44, Background = Brushes.Transparent, BorderThickness = new(0) };
    readonly TextBlock today = Text(size: 14, color: "Quiet"), position = Text(size: 19, weight: FontWeight.Bold);
    readonly Border room = new();
    readonly Grid turn;
    readonly List<(Button Seat, StackPanel Inside, TextBlock Mark, string Name, int[] Shown)> seats = [];
    SeatingPlan? plan;
    string offered = "";
    bool filling;
    (Button Seat, IDisposable Timer, Action Count)? tapped;

    public SeatsView(Remote remote, Action tap)
    {
        (this.remote, this.tap) = (remote, tap);
        classes.Named("Klasse");
        classes.SelectionChanged += (_, _) => { if (!filling && classes.SelectedItem is ComboBoxItem { Tag: string id }) remote.Choose(id); };
        position.HorizontalAlignment = HorizontalAlignment.Center;
        position.TextAlignment = TextAlignment.Center;
        position.Width = 100;
        turn = Parts.Turn(remote, main: false, position);
        turn.Height = 52;
        var board = new Border { CornerRadius = new(13), Padding = new(48, 4), HorizontalAlignment = HorizontalAlignment.Center, Child = Text("Tafel", 13, color: "Quiet") }.Tint(Border.BackgroundProperty, "Line");
        room.SizeChanged += (_, _) => Fit();
        Content = new Grid { RowDefinitions = new("Auto,*,Auto,Auto"), RowSpacing = 8, Children = { Row(classes, today).At(0), room.At(1), board.At(2), turn.At(3) } };
    }

    public void Refresh(State state)
    {
        if (remote.Class is not { } now) return;
        IsEnabled = remote.Online;
        Offer(now);
        if (now.Id != plan?.Id || now.Rows != plan.Rows || now.Cols != plan.Cols || !now.Seats.SequenceEqual(plan.Seats))
        {
            plan = now;
            Fill();
        }
        var counts = remote.Classes.Today.GetValueOrDefault(now.Id) ?? [];
        today.Say($"heute: {counts.Values.Sum()} ×");
        foreach (var (seat, _, mark, name, shown) in seats)
        {
            var count = counts.GetValueOrDefault(name);
            if (count == shown[0]) continue;
            if (shown[0] >= 0) tap();
            shown[0] = count;
            mark.Text = Mark.Symbol(count);
            seat.Tint(BackgroundProperty, Shade(count));
            seat.Named(count == 0 ? name : $"{name}, {count} {(count == 1 ? "Meldung" : "Meldungen")}");
        }
        turn.IsVisible = state.Phase == Phase.Showing;
        position.Text = $"{state.Slide} / {state.Count}";
    }

    void Offer(SeatingPlan now)
    {
        var plans = remote.Classes.Plans;
        var names = string.Join('\n', plans.Select(p => $"{p.Id} {p.Name}").Append(now.Id));
        if (names == offered) return;
        (offered, filling) = (names, true);
        classes.ItemsSource = plans.Select(p => new ComboBoxItem { Content = p.Name == "" ? "Ohne Namen" : p.Name, Tag = p.Id, MinHeight = 44 }).ToArray();
        classes.SelectedIndex = Array.FindIndex(plans, p => p.Id == now.Id);
        filling = false;
    }

    void Fill()
    {
        seats.Clear();
        var grid = new UniformGrid { Rows = plan!.Rows, Columns = plan.Cols, RowSpacing = 6, ColumnSpacing = 6, UseLayoutRounding = false };   // aufgerundet stünde der letzte Platz über
        foreach (var name in plan.Seats)
        {
            if (name == "")
            {
                grid.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1, StrokeDashArray = [4, 4] }.Tint(Shape.StrokeProperty, "Line"));
                continue;
            }
            var label = new TextBlock { Text = name.Replace(' ', '\n'), FontSize = 17, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var mark = new TextBlock { FontSize = 20, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center, Height = 26, VerticalAlignment = VerticalAlignment.Center };
            var inside = new StackPanel { Spacing = 2, Children = { label, mark } };
            var seat = new Button
            {
                Template = Parts.Flat, CornerRadius = new(8), Padding = new(4), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = inside }   // lange Namen und enge Plätze: kleiner, bis es passt
            };
            seat.Click += (_, _) => Tap(seat, name);
            seats.Add((seat, inside, mark, name, [-1]));
            grid.Children.Add(seat);
        }
        room.Child = grid;
        Fit();
    }

    /// Bei niedrigen Plätzen, etwa am quer gehaltenen Handy, steht die Mitarbeit neben dem Namen statt darunter.
    void Fit()
    {
        var low = plan is not null && room.Bounds.Height / plan.Rows < 58;
        foreach (var seat in seats) (seat.Inside.Orientation, seat.Inside.Spacing) = low ? (Orientation.Horizontal, 8) : (Orientation.Vertical, 2);
    }

    void Tap(Button seat, string name)
    {
        var id = plan!.Id;
        var before = tapped;
        before?.Timer.Dispose();
        if (before?.Seat == seat)
        {
            tapped = null;
            if (remote.Classes.Today.GetValueOrDefault(id)?.GetValueOrDefault(name) > 0) remote.Send(new Mark(id, name, -1));
            return;
        }
        before?.Count();   // Wer schnell zwei Namen antippt, meint beide.
        void Count() { tapped = null; remote.Send(new Mark(id, name, 1)); }
        tapped = (seat, DispatcherTimer.RunOnce(Count, Twice), Count);
    }
}
