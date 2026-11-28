import Foundation
import Observation
import RemoteKit

/// Sitzpläne und Mitarbeitsprotokoll. Liegen nur auf dem Mac (Quelle der Wahrheit), das iPhone bekommt eine Kopie.
@MainActor @Observable
final class Gradebook {
    struct Store: Codable {
        var plans: [SeatingPlan] = []
        var log: [String: [String: [String: Int]]] = [:]   // Plan-ID → Tag (yyyy-MM-dd) → Name → Anzahl
    }

    private(set) var store: Store
    /// Bei jeder Änderung (zum Weiterschicken ans iPhone).
    @ObservationIgnored var onChange: (() -> Void)?

    static let file = URL.applicationSupportDirectory.appending(path: "Folienheld/klassen.json")

    init() {
        store = (try? Data(contentsOf: Self.file)).flatMap { try? JSONDecoder().decode(Store.self, from: $0) } ?? Store()
    }

    var plans: [SeatingPlan] { store.plans }

    static var today: String { Date.now.formatted(.iso8601.year().month().day()) }

    var todayLog: [String: [String: Int]] { store.log.compactMapValues { $0[Self.today] } }

    func log(_ planID: String) -> [String: [String: Int]] { store.log[planID] ?? [:] }

    // ponytail: Einträge hängen am Namen; wer umbenannt wird, beginnt neu (alte Einträge bleiben im Export).
    func mark(plan: String, student: String, delta: Int) {
        guard store.plans.contains(where: { $0.id == plan }) else { return }
        let n = max(0, (store.log[plan, default: [:]][Self.today]?[student] ?? 0) + delta)
        store.log[plan, default: [:]][Self.today, default: [:]][student] = n == 0 ? nil : n
        save()
    }

    func upsert(_ plan: SeatingPlan) {
        if let i = store.plans.firstIndex(where: { $0.id == plan.id }) { store.plans[i] = plan } else { store.plans.append(plan) }
        save()
    }

    func delete(_ id: String) {
        store.plans.removeAll { $0.id == id }
        store.log[id] = nil
        save()
    }

    private func save() {
        try? FileManager.default.createDirectory(at: Self.file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? JSONEncoder().encode(store).write(to: Self.file, options: .atomic)
        onChange?()
    }
}
