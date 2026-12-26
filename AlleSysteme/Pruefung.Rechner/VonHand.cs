#if !WINDOWS
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Folienheld.Pruefung;

static partial class Checks
{
    /// Zum Ausprobieren mit einem echten Handy im selben WLAN: die App am Rechner auf diesem Mac, dazu ein Fenster, das PowerPoint und Beamer
    /// spielt. In `folder` bleiben Kopplung und Protokoll. Gehört vor das erste `await`, denn Fenster brauchen am Mac den ersten Thread.
    static int ByHand(string folder)
    {
        Directory.CreateDirectory(folder);
        using var file = new StreamWriter(System.IO.Path.Combine(folder, "protokoll.txt")) { AutoFlush = true };
        var diary = TextWriter.Synchronized(file);
        void Log(string text) => diary.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");

        var stage = new Stage { Name = "Mac zum Testen", Folder = folder };
        stage.Office!.Open("Das Sonnensystem.pptx", @"C:\Schule\", Planets());
        var station = new Station(stage, Log);
        station.Book.Put(new Demo().Classes.Plans[0]);
        var (points, last, gap) = (0, 0L, TimeSpan.Zero);
        station.Computer.Received += m =>
        {
            if (m is Laser)
            {
                var now = Stopwatch.GetTimestamp();
                if (points++ > 0 && Stopwatch.GetElapsedTime(last, now) is var pause && pause > gap) gap = pause;
                last = now;
                return;
            }
            if (points > 0) Log($"Laser: {points} Punkte, längste Pause {gap.TotalMilliseconds:0} ms");
            (points, gap) = (0, TimeSpan.Zero);
            Log($"vom Handy: {m}");
        };
        return AppBuilder.Configure(() => new App(station)).UseAvaloniaNative().UseSkia().UseHarfBuzz().WithInterFont()
            .AfterSetup(_ => new Beamer(stage, station.Show).Show())
            .StartWithClassicDesktopLifetime([]);
    }

    sealed class Stage : Desk
    {
        readonly Lock gate = new();
        ((double X, double Y) From, (double X, double Y) To, long Since, string Color, double Size)? aim;

        public override void Laser(double x, double y, double aspect, string color, double size)
        {
            lock (gate) aim = (Dot() is { } d ? (d.X, d.Y) : (x, y), (x, y), Stopwatch.GetTimestamp(), color, size);
        }

        public override void LaserOff() { lock (gate) aim = null; }

        /// Wo der Punkt gerade ist. Er gleitet und verschwindet wie der echte unter Windows (LaserWindow).
        public (double X, double Y, string Color, double Size)? Dot()
        {
            lock (gate)
            {
                if (aim is not { } a || Stopwatch.GetElapsedTime(a.Since).TotalMilliseconds is var age && age > 1000) return null;
                var part = Math.Min(1, age / 50);
                return (a.From.X + (a.To.X - a.From.X) * part, a.From.Y + (a.To.Y - a.From.Y) * part, a.Color, a.Size);
            }
        }
    }

    sealed class Beamer : Window
    {
        public Beamer(Stage stage, Show show)
        {
            var pictures = Enumerable.Range(1, Demo.Deck.Count).Select(n => new Bitmap(new MemoryStream(Demo.Picture(n)))).ToArray();
            var slide = new Image();
            var text = new TextBlock { Foreground = Brushes.Silver, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var dot = new Ellipse { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            (Title, Width, Height, Background, Content) = ("PowerPoint, nachgebaut", 960, 540, Brushes.Black, new Panel { Children = { slide, text, dot } });
            (WindowStartupLocation, Position) = (WindowStartupLocation.Manual, new(40, 80));
            new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
            {
                var state = show.State;
                var on = state.Phase == Phase.Showing && !state.Black;
                slide.Source = on && state.Slide >= 1 && state.Slide <= pictures.Length ? pictures[state.Slide - 1] : null;
                text.Text = state.Phase != Phase.Showing ? "Hier läuft die Show. Starte sie am Handy." : on && slide.Source is null ? "Ende der Präsentation" : "";
                dot.IsVisible = stage.Dot() is not null;
                if (stage.Dot() is not { } d) return;
                var (width, height) = (ClientSize.Width, ClientSize.Height);
                var tall = Math.Min(height, width * 9 / 16);
                var radius = Math.Max(3, tall * 0.011 * d.Size);
                (dot.Width, dot.Height, dot.Fill) = (2 * radius, 2 * radius, Brush.Parse(d.Color));
                dot.Margin = new(width / 2 + (d.X - 0.5) * tall * 16 / 9 - radius, height / 2 + (d.Y - 0.5) * tall - radius, 0, 0);
            }).Start();
        }
    }
}
#endif
