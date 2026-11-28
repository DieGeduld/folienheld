import Foundation

/// Folienliste einer Präsentation: welche Folien ausgeblendet sind und wie viele Aufbauschritte sie haben.
/// PowerPoint meldet physische Foliennummern (inkl. ausgeblendeter); das iPhone sieht nur sichtbare.
public struct Deck: Sendable, Equatable {
    public struct Slide: Sendable, Equatable {
        public var hidden: Bool
        public var steps: Int
        public init(hidden: Bool, steps: Int) { self.hidden = hidden; self.steps = steps }
    }
    public var slides: [Slide]   // Index 0 = physische Folie 1
    public init(slides: [Slide]) { self.slides = slides }

    /// Parst die Ausgabe von `ppt.applescript slides`: je Zeile "<nr> <true|false> <schritte>".
    public init(parsing text: String) {
        slides = text.split(whereSeparator: \.isNewline).compactMap { line in
            let f = line.split(separator: " ")
            guard f.count == 3, let steps = Int(f[2]) else { return nil }
            return Slide(hidden: f[1] == "true", steps: max(0, steps))
        }
    }

    /// Parst die Ausgabe von `ppt.applescript notes`: "### <nr>" je Folie, dann der Text.
    /// PowerPoint trennt Absätze mit \r und Zeilen mit \u{0B}; beides wird zu \n.
    public static func parseNotes(_ text: String) -> [String] {
        var notes: [String] = []
        // Erst vereinheitlichen: "\r\n" ist in Swift ein einziges Zeichen und würde nicht an "\n" getrennt.
        let text = text.replacingOccurrences(of: "\r", with: "\n").replacingOccurrences(of: "\u{0B}", with: "\n")
        for line in text.split(separator: "\n", omittingEmptySubsequences: false) {
            if line.hasPrefix("### "), Int(line.dropFirst(4)) != nil { notes.append(""); continue }
            guard !notes.isEmpty else { continue }
            notes[notes.count - 1] += (notes[notes.count - 1].isEmpty ? "" : "\n") + line
        }
        return notes.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
    }

    /// Notizen nur der sichtbaren Folien (Index 0 = sichtbare Folie 1).
    public func visibleNotes(_ all: [String]) -> [String] {
        slides.indices.filter { !slides[$0].hidden }.map { all.indices.contains($0) ? all[$0] : "" }
    }

    public var visibleCount: Int { slides.filter { !$0.hidden }.count }

    /// Physisch (1-basiert) → sichtbar (1-basiert). Eine ausgeblendete Folie (per Taste angesprungen)
    /// bekommt die Nummer der letzten sichtbaren davor, mindestens 1.
    public func visible(_ physical: Int) -> Int {
        max(1, slides.prefix(physical).filter { !$0.hidden }.count)
    }

    /// Sichtbar (1-basiert) → physisch (1-basiert), nil wenn außerhalb.
    public func physical(_ visible: Int) -> Int? {
        var n = 0
        for (i, s) in slides.enumerated() where !s.hidden {
            n += 1
            if n == visible { return i + 1 }
        }
        return nil
    }

    public func steps(_ physical: Int) -> Int {
        slides.indices.contains(physical - 1) ? slides[physical - 1].steps : 0
    }

    /// Aufbauschritt schätzen: PowerPoint verrät ihn nicht. Bleibt die Folie gleich, zählt "Weiter"/"Zurück"
    /// einen Schritt; vorwärts auf eine neue Folie heißt Schritt 0, rückwärts heißt Endzustand.
    /// ponytail: Aufbauschritte, die am Mac per Tastatur/Klicker ausgelöst werden, sieht das nicht (CGEventTap, falls nötig).
    public func step(from old: (slide: Int, step: Int), to new: Int, command: Command?) -> Int {
        let max = steps(new)
        if new == old.slide {
            switch command {
            case .next: return min(old.step + 1, max)
            case .previous: return Swift.max(old.step - 1, 0)
            default: return old.step
            }
        }
        return new > old.slide ? 0 : max
    }
}
