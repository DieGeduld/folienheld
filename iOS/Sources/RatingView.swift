import SwiftUI
import RemoteKit

/// Sitzplan aus Sicht der Lehrkraft (Tafel unten). Tippen = Mitarbeit +1, Doppeltippen = −1.
/// Läuft eine Präsentation, bleibt unten eine schmale Folienleiste zum Weiterblättern.
struct RatingView: View {
    let client: Client
    @State private var planID: String?

    /// Gewählte Klasse, gemerkt je Präsentation (sonst die zuletzt gewählte).
    private var key: String { "class|" + (client.state?.title ?? "") }
    private var plan: SeatingPlan? { client.classes.first { $0.id == planID } ?? client.classes.first }

    var body: some View {
        VStack(spacing: 8) {
            if let plan {
                HStack {
                    Picker("Klasse", selection: Binding(get: { plan.id }, set: choose)) {
                        ForEach(client.classes) { Text($0.name).tag($0.id) }
                    }
                    .pickerStyle(.menu)
                    Spacer()
                    Text("heute: \((client.today[plan.id] ?? [:]).values.reduce(0, +)) ×").font(.caption).foregroundStyle(.secondary)
                }
                Grid(horizontalSpacing: 6, verticalSpacing: 6) {
                    ForEach(0..<plan.rows, id: \.self) { r in
                        GridRow {
                            ForEach(0..<plan.cols, id: \.self) { c in
                                Seat(client: client, plan: plan.id, name: plan.seat(r, c), count: client.today[plan.id]?[plan.seat(r, c)] ?? 0)
                            }
                        }
                    }
                }
                .frame(maxHeight: .infinity)
                Text("Tafel").font(.caption).foregroundStyle(.secondary)
                    .padding(.horizontal, 40).padding(.vertical, 3).background(.quaternary, in: Capsule())
            }
            if let s = client.state, s.phase == .showing { slideBar(s) }
        }
        .padding(.horizontal)
        .padding(.bottom, 4)
        .onAppear { planID = UserDefaults.standard.string(forKey: key) ?? UserDefaults.standard.string(forKey: "lastClass") }
    }

    private func choose(_ id: String) {
        planID = id
        UserDefaults.standard.set(id, forKey: key)
        UserDefaults.standard.set(id, forKey: "lastClass")
    }

    private func slideBar(_ s: ShowState) -> some View {
        HStack {
            Button { client.send(.previous) } label: { Image(systemName: "chevron.left").frame(maxWidth: .infinity, maxHeight: .infinity) }
            Text("\(s.slide) / \(s.count)").font(.headline).monospacedDigit().frame(width: 90)
            Button { client.send(.next) } label: { Image(systemName: "chevron.right").frame(maxWidth: .infinity, maxHeight: .infinity) }
        }
        .font(.title2.bold())
        .buttonStyle(.bordered)
        .frame(height: 50)
    }
}

private struct Seat: View {
    let client: Client
    let plan: String
    let name: String
    let count: Int

    var body: some View {
        if name.isEmpty {
            RoundedRectangle(cornerRadius: 8).strokeBorder(.quaternary, style: StrokeStyle(lineWidth: 1, dash: [4]))
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            VStack(spacing: 2) {
                Text(name).font(.callout).lineLimit(2).minimumScaleFactor(0.5).multilineTextAlignment(.center)
                Text(count > 0 ? Participation.symbol(count) : " ").font(.title3.bold())
            }
            .padding(4)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(color, in: RoundedRectangle(cornerRadius: 8))
            .contentShape(RoundedRectangle(cornerRadius: 8))
            // Doppeltippen zuerst: so löst ein Doppeltipp kein +1 aus (einfaches Tippen wartet dafür ~0,3 s)
            .onTapGesture(count: 2) { if count > 0 { client.send(.mark(plan: plan, student: name, delta: -1)) } }
            .onTapGesture { client.send(.mark(plan: plan, student: name, delta: 1)) }
            .accessibilityAddTraits(.isButton)
            .accessibilityHint("Tippen: Mitarbeit plus eins, doppelt tippen: eins weniger")
            .sensoryFeedback(trigger: count) { old, new in new > old ? .increase : .decrease }
        }
    }

    private var color: Color {
        switch count {
        case 0: .secondary.opacity(0.12)
        case 1: .yellow.opacity(0.35)
        case 2: .green.opacity(0.35)
        default: .green.opacity(0.7)
        }
    }
}
