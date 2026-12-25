import Foundation

/// iPhone → Mac.
public enum Command: Codable, Sendable, Equatable {
    case next, previous
    case goTo(Int)          // sichtbare Foliennummer, 1-basiert
    case startShow, endShow
    case black(Bool)
    case requestState       // nach jeder (Wieder-)Verbindung
    case needImages(deck: String, slides: [Int])   // was dem iPhone-Zwischenspeicher fehlt
    case pointer(x: Double, y: Double)   // Laserpointer an/bewegt; 0…1 auf der Folie, Ursprung oben links (unreliable)
    case pointerUp                       // Laserpointer aus (reliable, darf nicht verloren gehen)
    case choose(String)                  // diese offene Präsentation verwenden (Name aus ShowState.open)
    case mark(plan: String, student: String, delta: Int)   // Mitarbeit +1 (Tippen) oder −1 (zurücknehmen)
}

/// Vollständiger Stand, den der Mac (einzige Quelle der Wahrheit) bei jeder Änderung schickt.
/// Ersetzt presentationInfo/slideChanged/status aus der Spezifikation durch eine Nachricht:
/// das iPhone muss nichts zusammensetzen, und ein Abgleich nach Wiederverbindung ist trivial.
public struct ShowState: Codable, Sendable, Equatable {
    public enum Phase: String, Codable, Sendable { case noPowerPoint, noPresentation, editing, showing }
    public var phase: Phase
    public var title: String
    public var slide: Int       // sichtbare Nummer, 1-basiert; 0 außerhalb der Show
    public var count: Int       // Anzahl sichtbarer Folien
    public var step: Int        // Aufbauschritt auf der aktuellen Folie (geschätzt, siehe Deck)
    public var steps: Int       // Aufbauschritte der aktuellen Folie
    public var black: Bool
    public var preparing = false   // Mac exportiert gerade Folienbilder
    public var open: [String] = [] // Namen aller offenen Präsentationen
    public var version: Int? = Wire.version   // fehlt bei Apps von vor 1.0

    public init(phase: Phase, title: String = "", slide: Int = 0, count: Int = 0, step: Int = 0, steps: Int = 0, black: Bool = false) {
        self.phase = phase; self.title = title; self.slide = slide; self.count = count
        self.step = step; self.steps = steps; self.black = black
    }
}

/// Inhalt einer Präsentation (nur sichtbare Folien). `id` ändert sich, wenn die Datei gespeichert wurde;
/// darunter legt das iPhone seinen Bild-Zwischenspeicher ab.
public struct DeckInfo: Codable, Sendable, Equatable {
    public var id: String
    public var count: Int
    public var aspect: Double      // Breite / Höhe der Folien
    public var notes: [String]     // Index 0 = sichtbare Folie 1
    public init(id: String, count: Int, aspect: Double, notes: [String]) {
        self.id = id; self.count = count; self.aspect = aspect; self.notes = notes
    }
}

/// Mac → iPhone.
public enum HostMessage: Codable, Sendable, Equatable {
    case state(ShowState)
    case error(String)
    case deck(DeckInfo)
    case image(deck: String, slide: Int, jpeg: Data)   // einmalig, JPEG ~1280 px
    case classes([SeatingPlan], today: [String: [String: Int]])   // Sitzpläne + heutige Mitarbeit (Plan-ID → Name → Anzahl)
}

/// Binäre Property-List statt JSON: Bilddaten gehen roh durch statt als Base64 (+33 %).
public enum Wire {
    /// Steigt nur, wenn alte Apps mit den Nachrichten nicht mehr zurechtkämen. Neue Felder kommen sonst einfach als Optional dazu.
    public static let version = 1
    public enum Outdated: Sendable { case thisApp, otherApp }
    /// Welche App ist zu alt? nil = beide passen zusammen. Ohne Angabe ist die Gegenseite von vor 1.0, das entspricht Version 1.
    public static func outdated(other: Int?) -> Outdated? {
        let other = other ?? 1
        return other == version ? nil : other < version ? .otherApp : .thisApp
    }

    public static func encode<T: Encodable>(_ value: T) -> Data {
        let e = PropertyListEncoder(); e.outputFormat = .binary
        return try! e.encode(value)
    }
    public static func decode<T: Decodable>(_ type: T.Type, _ data: Data) -> T? { try? PropertyListDecoder().decode(type, from: data) }
}
