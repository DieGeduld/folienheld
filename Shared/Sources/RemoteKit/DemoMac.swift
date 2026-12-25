import Foundation

/// Spielt den Mac, damit man die Fernbedienung ohne Mac ausprobieren kann (auch die Prüfer im App Store müssen das können).
/// Beantwortet jeden Befehl so wie die Mac-App. Die Klasse ist erfunden.
public struct DemoMac: Sendable {
    public private(set) var state: ShowState
    public let plan = SeatingPlan(id: "demo", name: "3B", rows: 4, cols: 5, seats: [
        "Anna", "Ben", "", "Clara", "David",
        "Emma", "Felix", "", "Greta", "Hannes",
        "Ida", "Jonas", "", "Klara", "Leo",
        "Mia", "Noah", "", "Olga", "Paul"])
    public private(set) var today = ["demo": ["Ben": 1, "Emma": 2, "Klara": 1, "Mia": 3, "Paul": 2]]

    public init(title: String, slides: Int) {
        state = ShowState(phase: .editing, title: title, count: slides)
        state.open = [title]
    }

    public mutating func handle(_ cmd: Command) {
        switch cmd {
        case .startShow: state.phase = .showing; state.slide = 1
        case .endShow: state.phase = .editing; state.slide = 0; state.black = false
        case .next: go(to: state.slide + 1)
        case .previous: go(to: state.slide - 1)
        case .goTo(let n): go(to: n)
        case .black(let on): state.black = on && state.phase == .showing
        case .mark(let id, let student, let delta):
            guard id == plan.id, plan.students.contains(student) else { return }
            let n = max(0, (today[id]?[student] ?? 0) + delta)
            today[id, default: [:]][student] = n == 0 ? nil : n
        case .requestState, .needImages, .pointer, .pointerUp, .choose: break
        }
    }

    private mutating func go(to slide: Int) {
        guard state.phase == .showing, 1...state.count ~= slide else { return }
        state.slide = slide
    }
}
