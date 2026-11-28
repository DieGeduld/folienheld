import Foundation

/// Sitzplan einer Klasse, so wie man ihn sieht: Zeile 0 = hinterste Reihe, die Tafel ist unten.
public struct SeatingPlan: Codable, Sendable, Equatable, Identifiable {
    public var id: String
    public var name: String
    public var rows: Int
    public var cols: Int
    public var seats: [String]   // rows × cols, zeilenweise; "" = leerer Platz

    public init(id: String = UUID().uuidString, name: String, rows: Int = 5, cols: Int = 6, seats: [String]? = nil) {
        self.id = id; self.name = name; self.rows = rows; self.cols = cols
        self.seats = seats ?? Array(repeating: "", count: rows * cols)
    }

    public func seat(_ r: Int, _ c: Int) -> String { seats[safe: r * cols + c] ?? "" }

    /// Raster ändern, ohne Namen zu verlieren, die noch hineinpassen.
    public mutating func resize(rows newRows: Int, cols newCols: Int) {
        var s = Array(repeating: "", count: newRows * newCols)
        for r in 0..<min(rows, newRows) { for c in 0..<min(cols, newCols) { s[r * newCols + c] = seat(r, c) } }
        rows = newRows; cols = newCols; seats = s
    }

    public var students: [String] { seats.filter { !$0.isEmpty } }

    /// Sitzplan aus einer CSV-Datei (z. B. aus Excel): jede Zelle ein Platz, so wie er in der Tabelle steht.
    public init(name: String, csv: String) {
        let sep: Character = csv.contains(";") ? ";" : ","
        var lines = csv.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n")
            .split(separator: "\n", omittingEmptySubsequences: false)
            .map { $0.split(separator: sep, omittingEmptySubsequences: false)
                .map { $0.trimmingCharacters(in: .whitespaces).trimmingCharacters(in: CharacterSet(charactersIn: "\"\u{FEFF}")) } }
        while let last = lines.last, last.allSatisfy(\.isEmpty) { lines.removeLast() }
        let cols = max(1, lines.map { cells in (cells.lastIndex { !$0.isEmpty } ?? -1) + 1 }.max() ?? 1)
        self.init(name: name, rows: max(1, lines.count), cols: cols,
                  seats: lines.flatMap { row in (0..<cols).map { row[safe: $0] ?? "" } } + (lines.isEmpty ? [""] : []))
    }
}

/// Mitarbeit: ~ nach einem Klick, + ab zwei, ++ ab drei (je Stunde = Tag).
public enum Participation {
    public static func symbol(_ count: Int) -> String {
        switch count { case ..<1: ""; case 1: "~"; case 2: "+"; default: "++" }
    }

    /// CSV für Excel (Strichpunkt, UTF-8 mit BOM): eine Zeile je Schüler, eine Spalte je Tag.
    /// Schüler, die nicht mehr im Plan sitzen, aber Einträge haben, kommen ans Ende.
    public static func csv(plan: SeatingPlan, log: [String: [String: Int]]) -> String {
        let days = log.filter { !$0.value.isEmpty }.keys.sorted()
        var names = plan.students
        for n in Set(log.values.flatMap(\.keys)).sorted() where !names.contains(n) { names.append(n) }
        let esc = { (s: String) in s.contains(";") || s.contains("\"") ? "\"\(s.replacingOccurrences(of: "\"", with: "\"\""))\"" : s }
        let lines = [(["Name"] + days).map(esc).joined(separator: ";")]
            + names.map { n in ([esc(n)] + days.map { symbol(log[$0]?[n] ?? 0) }).joined(separator: ";") }
        return "\u{FEFF}" + lines.joined(separator: "\r\n") + "\r\n"
    }
}

extension Array {
    public subscript(safe i: Int) -> Element? { indices.contains(i) ? self[i] : nil }
}
