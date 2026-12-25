import SwiftUI
import RemoteKit

/// Verbunden: Startbildschirm außerhalb der Show, Präsentationsansicht während der Show.
/// Gibt es Klassen am Mac, lässt sich oben zwischen Folien und Mitarbeit wechseln.
struct RemoteView: View {
    let client: Client
    @State private var rating = false

    var body: some View {
        VStack(spacing: 8) {
            if !client.online {   // abgerissen: letzter Stand bleibt stehen, bis die Verbindung wieder da ist
                notice(.orange) {
                    Label { Text("Verbindung unterbrochen – verbinde neu …") } icon: { ProgressView() }
                    if let e = client.pairingError { Text(e).font(.caption).foregroundStyle(.orange) }
                    Button("Zur Mac-Liste") { client.reconnecting = false }.font(.caption)
                }
            }
            if client.demo != nil {
                notice(.blue) {
                    HStack {
                        Text("Demo ohne Mac")
                        Spacer()
                        Button("Beenden") { client.endDemo() }
                    }
                    .padding(.horizontal, 6)
                }
            }
            if let old = client.outdated {
                notice(.orange) {
                    Text(old == .thisApp ? "Folienheld auf diesem Gerät ist zu alt. Bitte im App Store aktualisieren." : "Die Mac-App ist zu alt. Bitte die neue Version laden.")
                    if old == .otherApp { Link("Zur Mac-App", destination: Site.home).font(.caption) }
                }
            }
            if !client.classes.isEmpty {
                Picker("Ansicht", selection: $rating) {
                    Label("Folien", systemImage: "play.rectangle").tag(false)
                    Label("Mitarbeit", systemImage: "person.3").tag(true)
                }
                .pickerStyle(.segmented).padding(.horizontal)
            }
            Group {
                if rating, !client.classes.isEmpty {
                    RatingView(client: client)
                } else if let s = client.state, s.phase == .showing {
                    PresentView(client: client, state: s)
                } else {
                    StartView(client: client).frame(maxHeight: .infinity)
                }
            }
            .disabled(!client.online)   // Befehle gingen jetzt verloren
        }
    }

    private func notice(_ color: Color, @ViewBuilder content: () -> some View) -> some View {
        VStack(spacing: 4, content: content)
            .font(.callout).padding(8).frame(maxWidth: .infinity)
            .background(color.opacity(0.15), in: RoundedRectangle(cornerRadius: 8)).padding(.horizontal)
    }
}

struct StartView: View {
    let client: Client

    var body: some View {
        VStack(spacing: 20) {
            Label(client.hostName, systemImage: "laptopcomputer").foregroundStyle(.secondary)
            if let s = client.state {
                Text(s.title).font(.headline).multilineTextAlignment(.center)
                switch s.phase {
                case .editing, .showing:
                    if s.open.count > 1, s.phase == .editing {
                        Picker("Präsentation", selection: Binding(get: { s.title }, set: { client.send(.choose($0)) })) {
                            ForEach(s.open, id: \.self) { Text($0).tag($0) }
                        }
                        .pickerStyle(.menu)
                    }
                    LoadStatus(client: client)
                    Button("Präsentation starten") { client.send(.startShow) }
                        .buttonStyle(.borderedProminent).controlSize(.large)
                case .noPresentation: Text("Keine Präsentation geöffnet")
                case .noPowerPoint: Text("PowerPoint läuft nicht")
                }
            } else {
                ProgressView()
            }
            if let e = client.lastError { Text(e).foregroundStyle(.red).font(.caption) }
        }
        .padding()
    }
}

/// Fortschritt beim Vorbereiten (Mac exportiert) und Laden der Folienbilder.
struct LoadStatus: View {
    let client: Client

    var body: some View {
        if client.state?.preparing == true {
            ProgressView("Mac bereitet Folien vor …")
        } else if let d = client.deck {
            if client.images.count < d.count {
                ProgressView("Folien laden", value: Double(client.images.count), total: Double(d.count))
                    .frame(maxWidth: 240)
            } else {
                Label("\(d.count) Folien bereit" + (client.imageLoadMillis.map { " (in \(String(format: "%.1f", locale: .current, Double($0) / 1000)) s geladen)" } ?? ""),
                      systemImage: "checkmark.circle").foregroundStyle(.secondary).font(.caption)
            }
        }
    }
}

struct PresentView: View {
    let client: Client
    let state: ShowState
    @AppStorage("notesSize") private var notesSize = 17.0
    @State private var started = Date.now
    @State private var showOverview = false
    @State private var size = CGSize.zero

    var body: some View {
        Group {
            if size.width > size.height * 1.2 {   // Querformat (iPad quer, iPhone quer)
                HStack(alignment: .top, spacing: 16) {
                    VStack(spacing: 10) { header; current; buttons.frame(height: 80) }
                    VStack(alignment: .leading, spacing: 10) { next; notes }
                        .frame(width: size.width * 0.32)
                }
            } else {                               // Hochformat
                VStack(spacing: 10) {
                    header
                    current
                    HStack(alignment: .top, spacing: 10) { next.frame(width: 130); notes }
                        .frame(maxHeight: .infinity)
                    buttons.frame(height: 96)
                }
            }
        }
        .padding(.horizontal)
        .onGeometryChange(for: CGSize.self) { $0.size } action: { size = $0 }
        .sheet(isPresented: $showOverview) { Overview(client: client, current: state.slide) }
    }

    private var current: some View {
        PointerSlide(client: client, slide: state.slide)
            .overlay { if state.black { Color.black.overlay(Text("Schwarz").foregroundStyle(.white)).allowsHitTesting(false) } }
    }

    private var next: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text("Nächste").font(.caption2).foregroundStyle(.secondary)
            if state.slide < state.count {
                SlideImage(client: client, slide: state.slide + 1)
            } else {
                Text("Ende").font(.caption).frame(maxWidth: .infinity, minHeight: 50).background(.quaternary)
            }
        }
    }

    private var buttons: some View {
        HStack(spacing: 12) {
            big("chevron.left") { client.send(.previous) }
            big("chevron.right") { client.send(.next) }
        }
    }

    private var header: some View {
        HStack(alignment: .firstTextBaseline) {
            Text("\(state.slide) / \(state.count)").font(.title2.bold()).monospacedDigit()
            if state.steps > 0 { Text("Aufbau \(state.step)/\(state.steps)").font(.caption).foregroundStyle(.secondary) }
            Spacer()
            // Vortrags-Timer, Tippen setzt zurück
            TimelineView(.periodic(from: .now, by: 1)) { ctx in
                Text(Duration.seconds(ctx.date.timeIntervalSince(started)).formatted(.time(pattern: .minuteSecond)))
                    .monospacedDigit()
            }
            .onTapGesture { started = .now }
            Menu {
                Button(state.black ? "Bild wieder an" : "Bildschirm schwarz", systemImage: "rectangle.fill") { client.send(.black(!state.black)) }
                Button("Folienübersicht", systemImage: "square.grid.2x2") { showOverview = true }
                Button("Timer zurücksetzen", systemImage: "timer") { started = .now }
                Button("Präsentation beenden", systemImage: "stop.fill", role: .destructive) { client.send(.endShow) }
            } label: {
                Image(systemName: "ellipsis.circle").font(.title2)
            }
        }
    }

    private var notes: some View {
        VStack(spacing: 4) {
            ScrollView {
                Text(client.deck?.notes[safe: state.slide - 1].flatMap { $0.isEmpty ? nil : $0 } ?? "Keine Notizen")
                    .font(.system(size: notesSize))
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .textSelection(.enabled)
            }
            HStack {
                Button("A−") { notesSize = max(11, notesSize - 2) }
                Button("A+") { notesSize = min(40, notesSize + 2) }
            }
            .font(.caption).buttonStyle(.bordered)
            .frame(maxWidth: .infinity, alignment: .trailing)
        }
    }

    private func big(_ symbol: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: 40, weight: .semibold)).frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(.borderedProminent)
    }
}

/// Aktuelle Folie mit Laserpointer: Finger auflegen und kurz halten → Pointer an, bewegen → Punkt folgt,
/// loslassen → aus. Ein schnelles Wischen (vor Ablauf der Haltezeit bewegt) löst nichts aus.
struct PointerSlide: View {
    let client: Client
    let slide: Int
    @State private var size = CGSize.zero
    @State private var finger: CGPoint?       // Fingerposition, solange der Pointer an ist
    @State private var lastSent = Date.distantPast
    static let interval = 1.0 / 30            // ponytail: feste 30 Updates/s, sieht am Beamer flüssig aus

    var body: some View {
        SlideImage(client: client, slide: slide)
            .overlay {
                if let p = finger {
                    Circle().fill(.red).frame(width: 16, height: 16).shadow(color: .red, radius: 6).position(p).allowsHitTesting(false)
                }
            }
            .overlay {
                HoldAndDrag { state, p in
                    switch state {
                    case .began: finger = p; send(p)
                    case .changed: if finger != nil { finger = p; send(p) }   // nil: Verbindung riss ab, während der Finger lag
                    default: release()
                    }
                }
            }
            .onGeometryChange(for: CGSize.self) { $0.size } action: { size = $0 }
            .task(id: finger == nil) {
                // Nachsenden, solange der Finger liegt: Die letzte Position kommt auch an, wenn ein Paket verloren ging
                // oder der Drosselung zum Opfer fiel – sonst bleibt der Punkt am Beamer hinter dem Finger stehen.
                while !Task.isCancelled, let p = finger {
                    send(p)
                    try? await Task.sleep(for: .seconds(Self.interval))
                }
            }
            .onDisappear { release() }
            .sensoryFeedback(.impact(weight: .medium), trigger: finger != nil) { _, on in on }
            // Verbindung weg: sonst sendet die Schleife nach der Neuverbindung eine alte Position.
            .onChange(of: client.online) { _, on in if !on { release() } }
    }

    private func release() {
        if finger != nil { client.send(.pointerUp) }
        finger = nil
    }

    private func send(_ p: CGPoint) {
        guard size.width > 0, -lastSent.timeIntervalSinceNow >= Self.interval else { return }
        lastSent = .now
        client.pointer(x: p.x / size.width, y: p.y / size.height)
    }
}

/// Halten, dann ziehen. UIKit statt SwiftUI: Am iPad erfährt eine SwiftUI-Geste vom Finger erst, wenn er sich rund
/// 15 Punkte bewegt hat; ein ruhig liegender Finger hätte den Pointer dort nie eingeschaltet (iPadOS 27).
private struct HoldAndDrag: UIViewRepresentable {
    let action: (UIGestureRecognizer.State, CGPoint) -> Void

    func makeUIView(context: Context) -> UIView {
        let press = UILongPressGestureRecognizer(target: context.coordinator, action: #selector(Coordinator.changed))
        press.minimumPressDuration = 0.2
        press.allowableMovement = 12
        let view = UIView()
        view.addGestureRecognizer(press)
        return view
    }

    func updateUIView(_ view: UIView, context: Context) { context.coordinator.action = action }
    func makeCoordinator() -> Coordinator { Coordinator(action) }

    @MainActor final class Coordinator: NSObject {
        var action: (UIGestureRecognizer.State, CGPoint) -> Void
        init(_ action: @escaping (UIGestureRecognizer.State, CGPoint) -> Void) { self.action = action }
        @objc func changed(_ press: UILongPressGestureRecognizer) { action(press.state, press.location(in: press.view)) }
    }
}

/// Folienbild oder Platzhalter, solange es noch lädt.
struct SlideImage: View {
    let client: Client
    let slide: Int

    var body: some View {
        let aspect = client.deck?.aspect ?? 16.0 / 9
        Group {
            if let img = client.images[slide] {
                Image(uiImage: img).resizable()
            } else {
                Rectangle().fill(.quaternary).overlay { VStack { Text("\(slide)"); ProgressView() } }
            }
        }
        .aspectRatio(aspect, contentMode: .fit)
        .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

struct Overview: View {
    let client: Client
    let current: Int
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollView {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 150))], spacing: 12) {
                    ForEach(1...max(1, client.deck?.count ?? 1), id: \.self) { n in
                        Button { client.send(.goTo(n)); dismiss() } label: {
                            VStack(spacing: 2) {
                                SlideImage(client: client, slide: n)
                                    .overlay { if n == current { RoundedRectangle(cornerRadius: 6).stroke(.tint, lineWidth: 3) } }
                                Text("\(n)").font(.caption)
                            }
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding()
            }
            .navigationTitle("Folien")
            .toolbar { Button("Fertig") { dismiss() } }
        }
    }
}
