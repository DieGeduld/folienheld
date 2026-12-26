using System.Text.Json;
using System.Text.Json.Serialization;

namespace Folienheld;

/// Alles, was Handy und Rechner einander sagen: als JSON, bei Folienbildern dahinter die Bilddaten.
/// Damit alte und neue Versionen miteinander können: Unbekannte Arten und Felder werden übergangen, neue Felder brauchen einen Standardwert.
/// Erst wenn das nicht mehr reicht, steigt `Hello.Oldest`.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "art", IgnoreUnrecognizedTypeDiscriminators = true)]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Ready), "ready")]
[JsonDerivedType(typeof(Paired), "paired")]
[JsonDerivedType(typeof(Next), "next")]
[JsonDerivedType(typeof(Previous), "previous")]
[JsonDerivedType(typeof(GoTo), "goTo")]
[JsonDerivedType(typeof(StartShow), "startShow")]
[JsonDerivedType(typeof(EndShow), "endShow")]
[JsonDerivedType(typeof(Black), "black")]
[JsonDerivedType(typeof(Choose), "choose")]
[JsonDerivedType(typeof(NeedImages), "needImages")]
[JsonDerivedType(typeof(Laser), "laser")]
[JsonDerivedType(typeof(LaserOff), "laserOff")]
[JsonDerivedType(typeof(Mark), "mark")]
[JsonDerivedType(typeof(State), "state")]
[JsonDerivedType(typeof(Problem), "problem")]
[JsonDerivedType(typeof(Deck), "deck")]
[JsonDerivedType(typeof(SlideImage), "image")]
[JsonDerivedType(typeof(Classes), "classes")]
public record Message
{
    internal byte[] Encode()
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(this, Json.Default.Message);
        return this is SlideImage image ? [.. json, .. image.Jpeg.Span] : json;
    }

    /// null: unverständlich oder eine Art, die erst eine neuere Version kennt.
    internal static Message? Decode(byte[] content)
    {
        try
        {
            var reader = new Utf8JsonReader(content);
            var m = JsonSerializer.Deserialize(ref reader, Json.Default.Message);
            return m is SlideImage image ? image with { Jpeg = content.AsMemory((int)reader.BytesConsumed) } : m?.GetType() == typeof(Message) ? null : m;
        }
        catch (JsonException) { return null; }
    }
}

// Beim Verbinden, siehe Greeting

/// Stellt ein Gerät vor. `Version` ist die eigene, `Oldest` die älteste, mit der es noch zurechtkommt. `Busy`: Das Handy bedient einen anderen Rechner.
sealed record Hello(Guid Id, string Name, int Version, int Oldest, bool Busy = false) : Message;
/// Handy: Die Verbindung gilt.
sealed record Ready : Message;
/// Rechner: Die Zahlen stimmen überein, die Kopplung gilt.
sealed record Paired : Message;

// Handy → Rechner

public sealed record Next : Message;
public sealed record Previous : Message;
/// Sichtbare Foliennummer, ab 1
public sealed record GoTo(int Slide) : Message;
public sealed record StartShow : Message;
public sealed record EndShow : Message;
public sealed record Black(bool On) : Message;
/// Diese offene Präsentation verwenden, Name aus `State.Open`
public sealed record Choose(string Presentation) : Message;
/// Folienbilder, die dem Handy fehlen, in dieser Reihenfolge und Breite (über Bluetooth kleiner). Ersetzt eine frühere Bitte.
public sealed record NeedImages(string Deck, int[] Slides, int Width) : Message;
/// Laserpointer an oder bewegt: 0…1 auf der Folie, Ursprung oben links. Kommt auch bei ruhendem Finger laufend; bleibt es 1 s aus, geht er aus.
public sealed record Laser(double X, double Y) : Message;
public sealed record LaserOff : Message;
/// Mitarbeit: +1 beim Tippen, −1 beim Zurücknehmen
public sealed record Mark(string Plan, string Student, int Delta) : Message
{
    /// ~ nach einer Meldung, + ab zwei, ++ ab drei am selben Tag
    public static string Symbol(int count) => count switch { < 1 => "", 1 => "~", 2 => "+", _ => "++" };
}

// Rechner → Handy. Nach `Device.Joined` schickt der Rechner Stand, Präsentation und Klassen vollständig.

public enum Phase { NoPowerPoint, NoPresentation, Editing, Showing }   // geht als Zahl über die Leitung: nur hinten ergänzen

/// Vollständiger Stand bei jeder Änderung. `Slide` ist 0 außerhalb der Show, `Deck` die Kennung der Präsentation, zu der er gehört.
public sealed record State(Phase Phase, string Title = "", string? Deck = null, int Slide = 0, int Count = 0, int Step = 0, int Steps = 0,
                           bool Black = false, bool Preparing = false, string[]? Open = null) : Message;
/// Was gerade nicht geht, für den Benutzer. "" heißt: wieder in Ordnung. Bis dahin, oder bis zur nächsten Verbindung, bleibt es stehen.
public sealed record Problem(string Text) : Message;
/// Eine Präsentation, nur sichtbare Folien. `Id` ändert sich, wenn die Datei gespeichert wurde; darunter merkt sich das Handy die Bilder.
public sealed record Deck(string Id, int Count, double Aspect, string[] Notes) : Message;
public sealed record SlideImage(string Deck, int Slide) : Message
{
    [JsonIgnore] public ReadOnlyMemory<byte> Jpeg { get; init; }
}
/// Sitzpläne und die heutige Mitarbeit: Plan, dann Name, dann Anzahl
public sealed record Classes(SeatingPlan[] Plans, Dictionary<string, Dictionary<string, int>> Today) : Message;
/// Zeile 0 ist die hinterste Reihe. `Seats` zeilenweise, "" ist ein leerer Platz.
public sealed record SeatingPlan(string Id, string Name, int Rows, int Cols, string[] Seats);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Message))]
[JsonSerializable(typeof(Memory))]
sealed partial class Json : JsonSerializerContext;
