import UIKit
import Observation
import MultipeerConnectivity
import RemoteKit

/// iPhone-Seite: schickt nur Befehle und zeigt an, was der Mac meldet (Mac = Quelle der Wahrheit).
@MainActor @Observable
final class Client {
    let link = Link(role: .client, name: UIDevice.current.name)
    private(set) var state: ShowState?
    private(set) var deck: DeckInfo?
    private(set) var images: [Int: UIImage] = [:]   // sichtbare Foliennummer → Bild
    private(set) var lastError: String?
    /// Sitzpläne und heutige Mitarbeit (Plan-ID → Name → Anzahl), nur im Speicher; die Daten liegen am Mac.
    private(set) var classes: [SeatingPlan] = []
    private(set) var today: [String: [String: Int]] = [:]
    /// Zeit vom Tippen bis zur Stand-Meldung des Macs (obere Schranke für "sichtbar am Beamer").
    private(set) var latencies: [Int] = []
    /// Dauer, bis alle fehlenden Folienbilder angekommen sind (nil = noch nicht fertig oder alles aus dem Cache).
    private(set) var imageLoadMillis: Int?
    /// Mac, für den gerade der Kopplungscode abgefragt wird.
    var codeFor: MCPeerID?
    private(set) var pairingError: String?
    /// Verbindung abgerissen, Neuverbindung läuft: Fernbedienung bleibt sichtbar statt der Mac-Liste.
    var reconnecting = false

    // ponytail: Token in UserDefaults statt Schlüsselbund; reicht, solange niemand das iPhone ausliest.
    @ObservationIgnored private let token: String = {
        if let t = UserDefaults.standard.string(forKey: "deviceToken") { return t }
        let t = UUID().uuidString
        UserDefaults.standard.set(t, forKey: "deviceToken")
        return t
    }()
    @ObservationIgnored private var code: String?
    @ObservationIgnored private var failures = 0
    @ObservationIgnored private var paired = Set(UserDefaults.standard.stringArray(forKey: "pairedHosts") ?? []) {
        didSet { UserDefaults.standard.set(Array(paired), forKey: "pairedHosts") }
    }

    @ObservationIgnored private var tappedAt: Date?
    @ObservationIgnored private var imagesRequestedAt: Date?
    private static let cacheRoot = URL.cachesDirectory.appending(path: "Slides")

    init() {
        link.onReceive = { [weak self] data, _ in self?.receive(data) }
        link.inviteContext = { [weak self] _ in self.map { Wire.encode(Hello(token: $0.token, code: $0.code)) } }
        link.onConnect = { [weak self] peer in
            guard let self else { return }
            paired.insert(peer.displayName); code = nil; pairingError = nil; failures = 0; reconnecting = false
            send(.requestState)
        }
        link.onDisconnect = { [weak self] _ in self?.reconnecting = true }
        link.onFailed = { [weak self] peer in
            guard let self else { return }
            if code != nil {
                link.preferredHost = nil
                pairingError = "Code falsch – oder ein anderes Gerät steuert gerade. Neuer Versuch mit dem Code aus der Menüleiste."
                codeFor = peer; code = nil
                return
            }
            // Gekoppelt, aber gescheitert: meist schlechte Verbindung, oder der Mac hält die alte noch. Die Suche startet
            // von selbst neu und versucht es weiter. Kopplung nicht verwerfen (sonst endet das automatische Verbinden);
            // nach 3 Fehlschlägen nur den Weg zum Code zeigen, falls der Mac das Gerät wirklich vergessen hat.
            // ponytail: Neuversuch etwa jede Sekunde (Link.beat); Backoff, falls der Akku leidet.
            failures += 1
            if failures >= 3 {
                pairingError = "\(peer.displayName) antwortet gerade nicht, Folienheld versucht es weiter. Hat der Mac dieses Gerät vergessen: in der Mac-Liste lange auf den Mac drücken → „Mit Code verbinden“."
            }
        }
    }

    /// Mac antippen: gekoppelt → direkt verbinden, sonst Code abfragen.
    func select(_ peer: MCPeerID) {
        pairingError = nil
        if paired.contains(peer.displayName) {
            link.preferredHost = peer.displayName   // bei Fehlschlag automatisch erneut versuchen
            link.connect(peer)
        } else { codeFor = peer }
    }

    func submit(code: String, for peer: MCPeerID) {
        self.code = code.trimmingCharacters(in: .whitespaces)
        codeFor = nil
        link.connect(peer)
    }

    func send(_ cmd: Command) {
        if cmd == .next || cmd == .previous { tappedAt = .now }
        link.send(Wire.encode(cmd))
    }

    /// Laserpointer: schnell und ohne Wiederholung; ein verlorener Punkt stört nicht.
    func pointer(x: Double, y: Double) { link.send(Wire.encode(Command.pointer(x: x, y: y)), reliable: false) }

    var medianLatency: Int? { latencies.isEmpty ? nil : latencies.sorted()[latencies.count / 2] }

    private func receive(_ data: Data) {
        switch Wire.decode(HostMessage.self, data) {
        case .state(let s):
            if let t = tappedAt, s.slide != state?.slide || s.step != state?.step {
                latencies.append(Int(Date.now.timeIntervalSince(t) * 1000))
                latencies = latencies.suffix(50)
                tappedAt = nil
            }
            state = s; lastError = nil
        case .error(let e): lastError = e
        case .deck(let d): receiveDeck(d)
        case .image(let id, let n, let jpeg): receiveImage(id, n, jpeg)
        case .classes(let c, let t): classes = c; today = t
        case nil: break
        }
    }

    /// Neuer oder bekannter Präsentationsstand: Bilder aus dem Zwischenspeicher laden, nur Fehlendes anfordern.
    private func receiveDeck(_ d: DeckInfo) {
        if d.id != deck?.id {
            images = [:]
            for n in 1...max(1, d.count) {
                if let img = UIImage(contentsOfFile: file(d.id, n).path) { images[n] = img }
            }
            // Alte Stände wegräumen
            for dir in (try? FileManager.default.contentsOfDirectory(at: Self.cacheRoot, includingPropertiesForKeys: nil)) ?? []
            where dir.lastPathComponent != d.id { try? FileManager.default.removeItem(at: dir) }
        }
        deck = d
        let missing = (1...max(1, d.count)).filter { images[$0] == nil && $0 <= d.count }
        imageLoadMillis = nil
        imagesRequestedAt = missing.isEmpty ? nil : .now
        if !missing.isEmpty { link.send(Wire.encode(Command.needImages(deck: d.id, slides: missing))) }
    }

    private func receiveImage(_ id: String, _ n: Int, _ jpeg: Data) {
        guard id == deck?.id, let img = UIImage(data: jpeg) else { return }
        images[n] = img
        try? FileManager.default.createDirectory(at: Self.cacheRoot.appending(path: id), withIntermediateDirectories: true)
        try? jpeg.write(to: file(id, n))
        if images.count == deck?.count, let t = imagesRequestedAt {
            imageLoadMillis = Int(Date.now.timeIntervalSince(t) * 1000)
            imagesRequestedAt = nil
        }
    }

    private func file(_ id: String, _ n: Int) -> URL { Self.cacheRoot.appending(path: "\(id)/\(n).jpg") }
}
