import Foundation
import Observation
import MultipeerConnectivity
import RemoteKit

/// Hält den Stand der Show (der Mac ist die einzige Quelle der Wahrheit), führt Befehle aus
/// und meldet jede Änderung an das iPhone.
@MainActor @Observable
final class ShowController {
    let link = Link(role: .host, name: ShowController.computerName)
    private(set) var state = ShowState(phase: .noPowerPoint)
    private(set) var lastError: String?
    private(set) var deckInfo: DeckInfo?
    /// Einmal-Code für die erste Kopplung; wird nach Gebrauch und nach 5 Fehlversuchen neu gewürfelt.
    private(set) var code = UserDefaults.standard.string(forKey: "pairingCode") ?? Pairing.newCode() {
        didSet { UserDefaults.standard.set(code, forKey: "pairingCode") }
    }
    /// Pause nach zu vielen falschen Codes.
    private(set) var lock = CodeLock()
    /// Passen iPhone- und Mac-App nicht mehr zusammen: welche ist zu alt?
    private(set) var outdated: Wire.Outdated?
    /// Tokens gekoppelter Geräte.
    private(set) var known = Set(UserDefaults.standard.stringArray(forKey: "pairedTokens") ?? []) {
        didSet { UserDefaults.standard.set(Array(known), forKey: "pairedTokens") }
    }

    @ObservationIgnored private let ppt = PowerPoint()
    @ObservationIgnored let pointer = PointerOverlay()
    @ObservationIgnored let book = Gradebook()
    @ObservationIgnored private var deck = Deck(slides: [])
    @ObservationIgnored private var deckKey = ""       // Pfad + Änderungsdatum + Folienzahl; ändert sich → neu einlesen
    @ObservationIgnored private var physical = 0       // physische Foliennummer
    @ObservationIgnored private var busy = false
    @ObservationIgnored private var controller = ""    // Token des Geräts, das gerade steuert
    @ObservationIgnored private var awake: NSObjectProtocol?   // verhindert Ruhezustand während der Show

    static var computerName: String { Foundation.Host.current().localizedName ?? "Mac" }

    func start() {
        link.onReceive = { [weak self] data, _ in
            guard let self, let cmd = Wire.decode(Command.self, data) else { return }
            switch cmd {   // ohne Umweg über PowerPoint, sofort
            case .needImages(let id, let slides): sendImages(id, slides)
            case .pointer(let x, let y):
                pointer.aspect = deckInfo?.aspect ?? 16.0 / 9
                pointer.move(x: x, y: y)
            case .pointerUp: pointer.hide()
            case .mark(let plan, let student, let delta): book.mark(plan: plan, student: student, delta: delta)
            default: Task { await self.handle(cmd) }
            }
        }
        link.onConnect = { [weak self] _ in
            self?.broadcast()
            if let d = self?.deckInfo { self?.link.send(Wire.encode(HostMessage.deck(d))) }
            self?.sendClasses()
        }
        book.onChange = { [weak self] in self?.sendClasses() }
        link.onDisconnect = { [weak self] _ in self?.pointer.hide() }   // Punkt nie stehen lassen
        link.shouldAccept = { [weak self] _, context in self?.accept(context) ?? false }
        UserDefaults.standard.set(code, forKey: "pairingCode")
        link.start()
        Task {   // Polling: erkennt Blättern direkt am Mac (Tastatur, Klicker)
            while true {
                await refresh(after: nil)
                try? await Task.sleep(for: .milliseconds(300))
            }
        }
    }

    func handle(_ cmd: Command) async {
        // ponytail: Befehle während eines laufenden Aufrufs werden verworfen statt eingereiht; reicht bei 30 ms pro Aufruf.
        guard !busy else { return }
        busy = true; defer { busy = false }
        do {
            switch cmd {
            case .next: _ = try await ppt.call("next")
            case .previous: _ = try await ppt.call("prev")
            case .startShow: _ = try await ppt.call("start")
            case .endShow: _ = try await ppt.call("stop")
            case .black(let on): _ = try await ppt.call(on ? "black" : "unblack"); state.black = on
            case .choose(let name): _ = try await ppt.call("choose", name)
            case .requestState, .needImages, .pointer, .pointerUp, .mark: break
            case .goTo(let n):
                guard let target = deck.physical(n) else { break }
                if PowerPoint.canType {
                    await ppt.typeSlideNumber(target)
                } else {
                    _ = try await ppt.call("goto", String(target))   // Rückfall: schrittweise
                }
            }
            lastError = nil
        } catch {
            lastError = error.localizedDescription
            link.send(Wire.encode(HostMessage.error(error.localizedDescription)))
        }
        await refresh(after: cmd, force: true)
    }

    /// Liest den Stand aus PowerPoint und schickt ihn, wenn er sich geändert hat.
    private func refresh(after cmd: Command?, force: Bool = false) async {
        guard force || !busy else { return }
        guard let line = try? await ppt.call("state") else { return }
        let f = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
        guard f.count >= 5, let pos = Int(f[1]), let total = Int(f[2]) else { return }

        var new = state
        new.title = f[3] == "-" ? "" : f[3]
        new.open = Array(f.dropFirst(5))
        switch f[0] {
        case "closed": new.phase = .noPowerPoint
        case "nopres": new.phase = .noPresentation
        case "editing": new.phase = .editing
        default: new.phase = .showing
        }

        // ponytail: erkennt Änderungen erst nach dem Speichern (Änderungsdatum der Datei), nicht ungespeicherte.
        let modified = (try? FileManager.default.attributesOfItem(atPath: f[4]))?[.modificationDate] as? Date
        let key = "\(f[4])|\(modified?.timeIntervalSince1970 ?? 0)|\(total)"
        if new.phase != .noPowerPoint, new.phase != .noPresentation, key != deckKey,
           let text = try? await ppt.call("slides") {
            deck = Deck(parsing: text); deckKey = key
            new.preparing = true
            Task { await loadContent(key: key) }
        }

        if new.phase == .showing, state.phase != .showing,
           let b = try? await ppt.call("showbounds") {   // Beamer-Bildschirm für den Laserpointer
            let v = b.split(separator: " ").compactMap { Double($0) }
            if v.count == 4 { pointer.autoScreen = PointerOverlay.screen(containingTopLeftRect: CGRect(x: v[0], y: v[1], width: v[2] - v[0], height: v[3] - v[1])) }
        }
        if new.phase != .showing { pointer.hide() }
        if new.phase == .showing, awake == nil {
            awake = ProcessInfo.processInfo.beginActivity(options: [.idleDisplaySleepDisabled, .idleSystemSleepDisabled], reason: "Präsentation läuft")
        } else if new.phase != .showing, let a = awake {
            ProcessInfo.processInfo.endActivity(a); awake = nil
        }

        if new.phase == .showing {
            var step = deck.step(from: (physical, state.step), to: pos, command: cmd)
            if case .goTo = cmd, PowerPoint.canType { step = 0 }   // per Taste angesprungen: Anfangszustand
            new.slide = deck.visible(pos); new.count = deck.visibleCount
            new.step = step; new.steps = deck.steps(pos)
            physical = pos
        } else {
            new.slide = 0; new.step = 0; new.steps = 0; new.black = false
            new.count = deck.visibleCount
            physical = 0
        }
        if new != state || force {
            state = new
            broadcast()
        }
    }

    private func accept(_ context: Data?) -> Bool {
        let hello = context.flatMap { Wire.decode(Hello.self, $0) }
        let requireCode = UserDefaults.standard.object(forKey: "requireCode") as? Bool ?? true
        switch Pairing.decide(hello, code: lock.isLocked() ? nil : code, known: known, connected: link.connecting || !link.connected.isEmpty ? controller : nil, requireCode: requireCode) {
        case .accept: break
        case .acceptAndLearn(let token):
            known.insert(token)
            code = Pairing.newCode()   // Code gilt nur einmal
            lock = CodeLock()
        case .reject(let wrongCode):
            if wrongCode, lock.wrongCode() { code = Pairing.newCode() }   // Durchprobieren erschweren
            return false
        }
        controller = hello?.token ?? ""
        outdated = Wire.outdated(other: hello?.version)
        return true
    }

    /// Alle gekoppelten Geräte vergessen und trennen; danach braucht jedes Gerät wieder den Code.
    func forgetDevices() {
        known = []
        code = Pairing.newCode()
        link.start()
    }

    /// Notizen lesen und Folienbilder bereitstellen (aus dem Zwischenspeicher oder per PDF-Export).
    /// ponytail: Der Export (6–9 s) blockiert in der Zeit die PowerPoint-Aufrufe; passiert nur beim Öffnen/Speichern.
    private func loadContent(key: String) async {
        let id = SlideCache.id(for: key)
        let count = deck.visibleCount
        do {
            let notes = deck.visibleNotes(Deck.parseNotes(try await ppt.call("notes")))
            if !SlideCache.isComplete(id, count: count) {
                try FileManager.default.createDirectory(at: SlideCache.outbox, withIntermediateDirectories: true)
                let pdf = SlideCache.outbox.appending(path: "\(id).pdf")
                _ = try await ppt.call("export", pdf.path)
                defer { try? FileManager.default.removeItem(at: pdf) }
                let pages = try await Task.detached { try SlideCache.split(pdf: pdf, id: id) }.value
                if pages != count { lastError = "Export: \(pages) Seiten statt \(count) Folien" }
            }
            guard key == deckKey else { return }   // inzwischen andere Präsentation
            SlideCache.prune(keeping: id)
            let info = DeckInfo(id: id, count: count, aspect: SlideCache.aspect(id), notes: notes)
            deckInfo = info
            link.send(Wire.encode(HostMessage.deck(info)))
        } catch {
            lastError = "Folien vorbereiten: \(error.localizedDescription)"
        }
        if key == deckKey { state.preparing = false; broadcast() }
    }

    /// Bilder einzeln schicken; das iPhone zeigt jede Folie, sobald sie da ist.
    private func sendImages(_ id: String, _ slides: [Int]) {
        guard id == deckInfo?.id else { return }
        for n in slides {
            guard let jpeg = try? Data(contentsOf: SlideCache.file(id, n)) else { continue }
            link.send(Wire.encode(HostMessage.image(deck: id, slide: n, jpeg: jpeg)))
        }
    }

    private func sendClasses() {
        link.send(Wire.encode(HostMessage.classes(book.plans, today: book.todayLog)))
    }

    private func broadcast() {
        link.send(Wire.encode(HostMessage.state(state)))
    }
}
