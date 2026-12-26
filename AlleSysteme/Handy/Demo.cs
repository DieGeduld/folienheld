namespace Folienheld;

/// Spielt den Rechner, damit man alles ohne ihn ausprobieren kann. Das müssen auch die Prüfer der App Stores können.
/// Dieselben Folien und dieselbe erfundene Klasse wie in der jetzigen iPhone-App.
public sealed class Demo
{
    public const string Title = "Das Sonnensystem";
    public static readonly Deck Deck = new("demo", 6, 16.0 / 9, [
        "Fragen: Welche Planeten kennt ihr schon?\nLicht aus, sobald alle sitzen.",
        "Reihum vorlesen lassen und mit dem Laserpointer zeigen: Finger auf die Folie legen und kurz halten.\nPluto gilt seit 2006 als Zwergplanet.",
        "Auf Merkur, Venus, Erde und Mars könnte man stehen, auf den vier Riesen nicht.",
        "Ginge die Sonne plötzlich aus, würden wir es erst nach gut 8 Minuten merken.\nBei Neptun dauert es mehr als 4 Stunden.",
        "Antwort: Jupiter. Sein Großer Roter Fleck ist breiter als die Erde.\nWer sich meldet, bekommt oben unter „Mitarbeit“ einen Tipp auf den Namen.",
        "Alle sprechen den Merksatz gemeinsam.\nHausübung: einen eigenen Merksatz erfinden."]);

    static readonly SeatingPlan Plan = new("demo", "3B", 4, 5, [
        "Anna", "Ben", "", "Clara", "David",
        "Emma", "Felix", "", "Greta", "Hannes",
        "Ida", "Jonas", "", "Klara", "Leo",
        "Mia", "Noah", "", "Olga", "Paul"]);

    readonly Dictionary<string, int> today = new() { ["Ben"] = 1, ["Emma"] = 2, ["Klara"] = 1, ["Mia"] = 3, ["Paul"] = 2 };

    public State State { get; private set; } = new(Phase.Editing, Title, Deck.Id, Count: Deck.Count, Open: [Title]);
    public Classes Classes => new([Plan], new() { [Plan.Id] = new(today) });

    public static byte[] Picture(int slide)
    {
        using var file = typeof(Demo).Assembly.GetManifestResourceStream($"{slide}.jpg")!;
        var jpeg = new byte[file.Length];
        file.ReadExactly(jpeg);
        return jpeg;
    }

    public void Handle(Message command)
    {
        switch (command)
        {
            case StartShow: State = State with { Phase = Phase.Showing, Slide = 1 }; break;
            case EndShow: State = State with { Phase = Phase.Editing, Slide = 0, Black = false }; break;
            case Next: Go(State.Slide + 1); break;
            case Previous: Go(State.Slide - 1); break;
            case GoTo to: Go(to.Slide); break;
            case Black black: State = State with { Black = black.On && State.Phase == Phase.Showing }; break;
            case Mark mark when Plan.Seats.Contains(mark.Student): today[mark.Student] = Math.Max(0, today.GetValueOrDefault(mark.Student) + mark.Delta); break;
        }
    }

    void Go(int slide)
    {
        if (State.Phase == Phase.Showing && slide >= 1 && slide <= Deck.Count) State = State with { Slide = slide, Black = false };
    }
}
