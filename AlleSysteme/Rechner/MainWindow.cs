using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Folienheld.Look;

namespace Folienheld;

/// Klappt am Symbol der App auf wie ein Menü: Handy, PowerPoint und Laserpointer. Beim Koppeln steht dort nur der QR-Code und danach die Frage nach
/// der Zahl. Zu geht es mit einem Klick daneben, noch einem aufs Symbol oder mit Esc.
sealed class MainWindow : Window
{
    readonly Station station;
    readonly StackPanel home = new() { Spacing = 12 }, code = new() { Spacing = 14 }, question = new() { Spacing = 14 };
    readonly TextBlock trouble = Text(size: 13, color: "Warn");

    readonly StackPanel phones = new() { Spacing = 12 };
    readonly TextBlock hint = Text(size: 13), outdated = Text(size: 13, color: "Warn");
    readonly Button pair;
    string listed = "";

    readonly TextBlock deck = Text(size: 16, weight: FontWeight.SemiBold), slide = Text(size: 13, color: "Quiet"), problem = Text(size: 13, color: "Warn");
    readonly ProgressBar progress = new() { Height = 4, MinHeight = 4 };
    readonly TextBlock wish = Text(size: 13, color: "Quiet");
    readonly Button allow;

    readonly TextBlock version = Text(size: 12, color: "Quiet");
    readonly Button update;

    readonly TextBlock codeTitle = Text(size: 20, weight: FontWeight.SemiBold);
    readonly QrCode qr = new() { Width = 288, Height = 288 };
    const string Ways = "Beide Geräte brauchen dasselbe WLAN oder eingeschaltetes Bluetooth.", Off = "Bluetooth ist an diesem Rechner aus. Schalte es ein, oder verbinde beide Geräte mit demselben WLAN.";
    readonly TextBlock ways = Text(Ways), off = Text(Off, color: "Warn");
    readonly Button stop;

    readonly TextBlock asked = Text(size: 20, weight: FontWeight.SemiBold), number = Text(size: 52, weight: FontWeight.Bold), who = Text(size: 13, color: "Quiet");
    Asking? shown;

    /// Damit die App nach dem Schließen des Fensters weiterläuft
    public bool Quitting { get; set; }
    long left;
    bool showed;
    /// Solange sie zu sehen sind
    public TrayHint? TrayHint { get; private set; }
    public Window? Licences { get; private set; }
    /// Nur solange ein Handy fehlt: Niemand meldet, wenn jemand Bluetooth ein- oder ausschaltet.
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow(Station station, WindowIcon icon, Action classes, Action quit)
    {
        this.station = station;
        Title = "Folienheld";
        Icon = icon;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = CanMaximize = CanMinimize = ShowInTaskbar = false;
        WindowDecorations = WindowDecorations.BorderOnly;
        Win32Properties.SetWindowCornerPreference(this, Win32Properties.WindowCornerPreference.Round);
        Topmost = true;
        this.Tint(BackgroundProperty, "Page");

        pair = Look.Button("Handy koppeln", station.Computer.Pair);
        allow = Look.Button("Erlauben …", () => station.Wish?.Allow());
        update = Look.Button("", () => _ = station.Updates!.Newer is null ? station.Updates.Search() : station.Updates.Install(() => Showing, () => Dispatcher.UIThread.Post(quit)));
        Activated += (_, _) => Refresh();   // zurück aus den Einstellungen des Systems
        home.Children.AddRange([
            Card(new ScrollViewer { MaxHeight = 190, Content = phones }, hint, outdated, pair),   // an einem Rechner im Klassenzimmer koppeln sich viele
            Card(deck, slide, progress, problem, wish, allow),
            Card(Row(Text("Laserpointer", weight: FontWeight.SemiBold), Swatches()), Sizes()),
            Wide(Look.Button("Klassen und Mitarbeit …", classes)),
            Footer(quit)]);

        qr.Named("QR-Code zum Koppeln");
        stop = Look.Button("Abbrechen", station.Computer.StopPairing);
        code.Children.AddRange([codeTitle, qr, Text("Öffne Folienheld am Handy und halte die Kamera auf diesen Code."), ways, off,
            Text("Wer den Code fotografiert, kommt damit allein nicht in deine Präsentation: Du bestätigst das Handy im nächsten Schritt.", 13, color: "Quiet"), Wide(stop)]);

        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.LetterSpacing = 8;
        question.Children.AddRange([asked, number, who, new UniformGrid { Columns = 2, ColumnSpacing = 10, Children = { Wide(Look.Button("Nein", () => Answer(false))), Wide(Look.Button("Ja, stimmt", () => Answer(true), main: true)) } }]);

        Content = new ScrollViewer { Content = new StackPanel { Margin = new(16), Spacing = 12, Children = { trouble, home, code, question } } };   // rollt nur auf sehr kleinen Bildschirmen
        Closing += (_, e) =>
        {
            if (Quitting || e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
            e.Cancel = true;
            station.Computer.StopPairing();
            Explain();
            Hide();
        };
        Opened += (_, _) => { TrayHint?.Close(); Refresh(); };   // nicht erst bei `Activated`: Windows holt es nicht immer nach vorn
        SizeChanged += (_, _) => station.Place(this);
        Deactivated += (_, _) => Dispatcher.UIThread.Post(() => { if (!IsActive) Leave(); });   // Nicht sofort: Auch `Hide` löst es aus, und zwar mittendrin.
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        clock.Tick += (_, _) => Refresh();
        Refresh();
    }

    /// Klappt es auf, auch wenn die App ein zweites Mal gestartet wird.
    public void Open()
    {
        Welcome();
        station.Place(this);
        Show();
        Activate();
        // Nach einem Update klappt es auf, während man vielleicht längst woanders arbeitet. Windows holt es dann nicht nach vorn, und kein Klick daneben schließt es.
        DispatcherTimer.RunOnce(() => { if (!station.InFront(this)) Leave(); }, TimeSpan.FromSeconds(10));
    }

    /// Ein Klick aufs Symbol. War es gerade offen, hat es derselbe Klick schon zugeklappt, denn er ging daneben: Dann bleibt es zu.
    public void Toggle()
    {
        if (IsVisible) Close();
        else if (!Quitting && Stopwatch.GetElapsedTime(left).TotalSeconds > 0.5) Open();
    }

    /// Jemand klickt woandershin. Beim Koppeln bleibt es offen: Sonst wäre der QR-Code weg, sobald sich ein Dialog des Systems davorschiebt.
    public void Leave()
    {
        if (!IsVisible || !home.IsVisible) return;
        left = Stopwatch.GetTimestamp();
        Close();
    }

    bool Showing => station.Show.State.Phase == Phase.Showing;

    static T Wide<T>(T control) where T : Control
    {
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        return control;
    }

    /// Beim ersten Mal gleich den Code zeigen: Ohne Handy gibt es hier nichts zu tun.
    void Welcome()
    {
        if (station.Computer.Known.Count == 0 && station.Computer.Step is PairingStep.None) station.Computer.Pair();
    }

    /// Nach dem ersten Schließen am PC. Sonst sähe es aus, als wäre die App beendet. Nicht während der Show, sonst stünde es am Beamer.
    void Explain()
    {
        if (!station.InTray || station.Settings.KnowsTray || Showing) return;
        station.Settings = station.Settings with { KnowsTray = true };
        TrayHint = new(Icon!, station.Place);
        TrayHint.Closed += (_, _) => TrayHint = null;
        TrayHint.Show();
    }

    void Answer(bool same)
    {
        if (shown is not null) station.Computer.Answer(shown, same);
    }

    Control Swatches()
    {
        var all = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var (name, color) in Settings.Colors)
        {
            var pick = new RadioButton
            {
                GroupName = "Farbe", IsChecked = station.Settings.LaserColor == name, MinWidth = 0, Padding = new(0),
                Template = new Avalonia.Controls.Templates.FuncControlTemplate<RadioButton>((b, _) =>
                {
                    var ring = new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = Brushes.Transparent, Child = new Ellipse { Width = 18, Height = 18, Fill = Brush.Parse(color) } }.Tint(Border.BorderBrushProperty, "Quiet");
                    void Mark() => ring.BorderThickness = new(b.IsChecked == true ? 2 : 0);
                    b.IsCheckedChanged += (_, _) => Mark();
                    Mark();
                    return ring;
                })
            }.Named(name);
            pick.IsCheckedChanged += (_, _) => { if (pick.IsChecked == true) station.Settings = station.Settings with { LaserColor = name }; };
            all.Children.Add(pick);
        }
        return all;
    }

    Control Sizes()
    {
        var size = new Slider { VerticalAlignment = VerticalAlignment.Center, Minimum = 0.5, Maximum = 2.5, Value = station.Settings.LaserSize, SmallChange = 0.1, LargeChange = 0.5 }.Named("Größe des Laserpunkts");
        size.Resources["SliderPreContentMargin"] = size.Resources["SliderPostContentMargin"] = new GridLength(0);   // sonst säße der Regler tiefer als sein Text
        size.ValueChanged += (_, e) => station.Settings = station.Settings with { LaserSize = Math.Round(e.NewValue, 2) };
        var label = Text("Größe", 13, color: "Quiet");
        Grid.SetColumn(size, 1);
        return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12, Children = { label, size } };
    }

    Control Footer(Action quit)
    {
        var start = new CheckBox { Content = "Beim Anmelden starten", IsChecked = station.StartsAtLogin };
        start.IsCheckedChanged += (_, _) =>
        {
            station.StartsAtLogin = start.IsChecked == true;
            start.IsChecked = station.StartsAtLogin;
        };
        return new StackPanel { Spacing = 8, Children = { Row(start, Look.Button("Beenden", quit)), Row(version, update), About.Links(ShowLicences, 12, 24) } };
    }

    /// In einem eigenen Fenster, denn dieses geht zu, sobald man daneben klickt.
    void ShowLicences()
    {
        if (Licences is null)
        {
            Licences = new Window
            {
                Title = "Lizenzen – Folienheld", Icon = Icon, Width = 640, Height = 660, MinWidth = 360, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = !station.InTray, CanMinimize = !station.InTray, Content = new ScrollViewer { Content = new Border { Padding = new(28, 24), Child = About.Licences() } }
            }.Tint(BackgroundProperty, "Card");
            Licences.Closed += (_, _) => Licences = null;
        }
        Licences.Show();
        Licences.Activate();
    }

    /// Zeigt den neuesten Stand. Nur auf dem Thread der Oberfläche aufrufen.
    public void Refresh()
    {
        var (computer, state) = (station.Computer, station.Show.State);
        Set(trouble, station.Book.Trouble);

        shown = computer.Asking;
        question.IsVisible = shown is not null;
        code.IsVisible = !question.IsVisible && computer.Step == PairingStep.Waiting;
        home.IsVisible = !question.IsVisible && !code.IsVisible;
        qr.Text = computer.Code;
        codeTitle.Text = computer.Known.Count == 0 ? "Willkommen! Kopple zuerst dein Handy." : "Handy koppeln";
        off.IsVisible = station.BluetoothOff;
        ways.IsVisible = !off.IsVisible;
        if (shown is not null)
        {
            asked.Text = $"Zeigt dein Handy {shown.Number}?";
            number.Text = shown.Number;
            who.Text = $"Es meldet sich „{shown.Name}“. Sag nur Ja, wenn diese Zahl auf deinem eigenen Handy steht.";
        }

        var (known, peer, route) = (computer.Known, computer.Peer, computer.PeerRoute);
        var rows = $"{peer?.Id} {route} {string.Join(' ', known.Select(k => $"{k.Id} {k.Name} {computer.Elsewhere(k.Id)}"))}";
        if (rows != listed)   // sonst ginge ein Klick ins Leere, wenn sich dabei gerade die Folie ändert
        {
            listed = rows;
            phones.Children.Clear();
            phones.Children.AddRange(known.Select(k => Phone(k, peer, route)));
        }
        Set(hint, known.Count == 0 ? "Noch kein Handy gekoppelt." : peer is not null ? null
            : known.Any(k => computer.Elsewhere(k.Id)) ? $"Zum Wechseln am Handy auf den Namen des anderen Rechners tippen und „{computer.Name}“ wählen."
            : $"Öffne Folienheld am Handy, dann verbindet es sich von selbst. {(off.IsVisible ? Off : Ways)}");
        clock.IsEnabled = IsVisible && (code.IsVisible || peer is null);
        pair.Content = known.Count == 0 ? "Handy koppeln" : "Weiteres Handy koppeln";
        Set(outdated, computer.Outdated switch
        {
            Outdated.Here => $"Diese App ist zu alt für die App am Handy. {(station.Updates is null ? "Bitte lade die neue Version." : "Such unten nach Updates.")}",
            Outdated.There => "Die App am Handy ist zu alt. Bitte aktualisiere sie.",
            _ => null
        });

        deck.Text = state.Phase switch
        {
            Phase.NoPowerPoint => "PowerPoint ist nicht offen",
            Phase.NoPresentation => "Keine Präsentation offen",
            _ => state.Title
        };
        Set(slide, state.Phase switch
        {
            Phase.Showing => $"Folie {state.Slide} von {state.Count}{(state.Steps > 0 ? $", Klick {state.Step} von {state.Steps}" : "")}{(state.Black ? ", schwarz" : "")}",
            Phase.Editing => $"{Slides(state.Count)}, die Show läuft noch nicht",
            _ => null
        });
        progress.IsVisible = Showing;
        if (Showing && !showed)   // Sonst stünde es am Beamer über der ersten Folie. Aufklappen geht danach trotzdem.
        {
            Leave();
            TrayHint?.Close();
        }
        showed = Showing;
        (progress.Maximum, progress.Value) = (Math.Max(1, state.Count), state.Slide);
        Set(problem, station.Show.Problem);
        Set(wish, station.Wish?.Text);
        allow.IsVisible = wish.IsVisible;

        var ready = station.Updates?.Newer is not null;
        version.Text = station.Updates is not { } updates ? $"Version {Updater.Mine.ToString(3)}" : ready && !updates.Busy && Showing ? $"{updates.Text} Aktualisieren geht nach der Präsentation." : updates.Text;
        update.IsVisible = station.Updates is not null;
        update.Content = ready ? "Jetzt aktualisieren" : "Nach Updates suchen";
        update.IsEnabled = station.Updates?.Busy == false && !(ready && Showing);
        update.Classes.Set("accent", ready);

        static void Set(TextBlock block, string? text) => (block.Text, block.IsVisible) = (text, text is not null);
    }

    Control Phone(Pairing phone, Pairing? peer, Route? route)
    {
        var here = phone.Id == peer?.Id;
        var dot = new Ellipse { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center }.Tint(Shape.FillProperty, here ? "Good" : "Line");
        var state = here ? route == Route.Bluetooth ? "Verbunden über Bluetooth" : "Verbunden über WLAN"
            : station.Computer.Elsewhere(phone.Id) ? "An einem anderen Rechner"
            : peer is null ? "Wird gesucht …" : "Nicht verbunden";
        var text = new StackPanel { Children = { Text(phone.Name, weight: FontWeight.SemiBold), Text(state, 13, color: "Quiet") } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (peer is not null && !here) buttons.Children.Add(Small("Wechseln", $"Zu {phone.Name} wechseln", () => station.Computer.Choose(phone.Id)));
        buttons.Children.Add(Small("Vergessen", $"{phone.Name} vergessen", () => station.Computer.Forget(phone.Id)));
        Grid.SetColumn(text, 1);
        Grid.SetColumn(buttons, 2);
        return new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 12, Children = { dot, text, buttons } };

        static Button Small(string text, string name, Action action)
        {
            var b = Look.Button(text, action).Named(name);
            (b.FontSize, b.Padding, b.VerticalAlignment) = (12, new(8, 3), VerticalAlignment.Center);
            return b;
        }
    }
}
