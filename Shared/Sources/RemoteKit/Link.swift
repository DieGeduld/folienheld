@preconcurrency import MultipeerConnectivity
import Observation

/// Multipeer-Verbindung für beide Seiten. Der Mac wirbt (host), das iPhone sucht (client).
/// Multipeer wählt selbst zwischen gemeinsamem Netz und WLAN von Gerät zu Gerät (kein Bluetooth); verschlüsselt ist Pflicht.
@MainActor @Observable
public final class Link: NSObject {
    public enum Role: Sendable { case host, client }
    public static let serviceType = "folienheld"   // muss zu NSBonjourServices passen

    public let role: Role
    public private(set) var found: [MCPeerID] = []
    public private(set) var connected: [MCPeerID] = []
    public var connecting: Bool { target != nil && connected.isEmpty }
    private var target: MCPeerID?   // Gegenstelle der Verbindung oder des laufenden Versuchs
    public private(set) var browseError: String?
    @ObservationIgnored public var onReceive: ((Data, MCPeerID) -> Void)?
    @ObservationIgnored public var onConnect: ((MCPeerID) -> Void)?
    @ObservationIgnored public var onDisconnect: ((MCPeerID) -> Void)?
    /// Client: Verbindungsversuch gescheitert (abgelehnt oder Zeitüberschreitung).
    @ObservationIgnored public var onFailed: ((MCPeerID) -> Void)?
    /// Host: entscheidet über Einladungen (Kontext = Hello). nil = alle annehmen.
    @ObservationIgnored public var shouldAccept: ((MCPeerID, Data?) -> Bool)?
    /// Client: Kontext für jede Einladung (Hello mit Token, beim ersten Mal mit Code).
    @ObservationIgnored public var inviteContext: ((MCPeerID) -> Data?)?

    @ObservationIgnored private var me: MCPeerID
    @ObservationIgnored private var session: MCSession
    @ObservationIgnored private var advertiser: MCNearbyServiceAdvertiser?
    @ObservationIgnored private var browser: MCNearbyServiceBrowser?
    @ObservationIgnored private var running = false
    @ObservationIgnored private var pulse: Task<Void, Never>?
    @ObservationIgnored private var seen: Set<MCPeerID> = []   // Client: von der laufenden Suche selbst gefunden
    @ObservationIgnored private var since = Date.now           // Client: Beginn der laufenden Suche oder Einladung
    /// Client: letztes Lebenszeichen des Macs. nil bis zum ersten Mal, eine ältere Mac-App schickt nämlich keine.
    @ObservationIgnored private var heard: Date?
    nonisolated private static let ping = Data([0])   // keine gültige Nachricht, ältere Versionen ignorieren sie
    /// Client: Name des zuletzt verbundenen Macs, wird automatisch wieder verbunden.
    @ObservationIgnored public var preferredHost: String? {
        get { UserDefaults.standard.string(forKey: "preferredHost") }
        set { UserDefaults.standard.set(newValue, forKey: "preferredHost") }
    }

    public init(role: Role, name: String) {
        self.role = role
        me = MCPeerID(displayName: String(name.prefix(60)))
        session = MCSession(peer: me, securityIdentity: nil, encryptionPreference: .required)
        super.init()
        session.delegate = self
    }

    /// `keepFound`: gefundene Macs in der Liste lassen (Neuversuch nach Abbruch, sonst zuckt die Liste).
    public func start(keepFound: Bool = false) {
        stop()
        running = true
        // Client: jedes Mal eine frische Kennung. Nach einem Abriss hält der Mac die alte Verbindung noch 10–45 s; so lange
        // läuft dieselbe Kennung bei Multipeer immer wieder in die Zeitüberschreitung, eine frische verbindet sofort.
        if role == .client { me = MCPeerID(displayName: me.displayName) }
        // Die alte Sitzung noch behalten: Multipeer liefert auch nach disconnect() Rückrufe nach, die App stürzt sonst ab.
        // Freigeben im Hintergrund, das blockiert rund 70 ms.
        Task.detached { [session] in try? await Task.sleep(for: .seconds(5)); withExtendedLifetime(session) {} }
        session = MCSession(peer: me, securityIdentity: nil, encryptionPreference: .required)
        session.delegate = self
        browseError = nil; since = .now
        found = keepFound ? found.filter(seen.contains) : []   // was schon die letzte Suche nicht mehr sah, fällt weg
        seen = []
        switch role {
        case .host:
            advertiser = MCNearbyServiceAdvertiser(peer: me, discoveryInfo: nil, serviceType: Self.serviceType)
            advertiser?.delegate = self
            advertiser?.startAdvertisingPeer()
        case .client:
            browser = MCNearbyServiceBrowser(peer: me, serviceType: Self.serviceType)
            browser?.delegate = self
            browser?.startBrowsingForPeers()
        }
        pulse = Task { [weak self] in
            while (try? await Task.sleep(for: .seconds(1))) != nil, let self { self.beat() }
        }
    }

    public func stop() {
        running = false
        pulse?.cancel(); heard = nil
        advertiser?.stopAdvertisingPeer(); advertiser = nil
        browser?.stopBrowsingForPeers(); browser = nil
        hangUp()
    }

    /// Verbindung trennen und das gleich hier melden, nicht erst per Rückruf: Im Hintergrund friert iOS die App ein, bevor der ankommt.
    private func hangUp() {
        session.disconnect()
        let lost = connected
        connected = []; target = nil
        lost.forEach { onDisconnect?($0) }
    }

    public func connect(_ peer: MCPeerID) {
        target = peer; since = .now
        // Kennt die laufende Suche den Mac noch nicht, verschluckt Multipeer die Einladung ohne jede Meldung: peerFound holt sie nach.
        guard seen.contains(peer) else { return }
        browser?.invitePeer(peer, to: session, withContext: inviteContext?(peer), timeout: 5)   // der Mac antwortet von selbst, normal in 0,3 s
    }

    /// reliable: Befehle und Stand (in Reihenfolge, mit Wiederholung). unreliable: Laserpointer.
    public func send(_ data: Data, reliable: Bool = true) {
        guard !connected.isEmpty else { return }
        try? session.send(data, toPeers: connected, with: reliable ? .reliable : .unreliable)
    }

    // MARK: Ereignisse (auf dem Main Actor)

    /// Jede Sekunde: Der Mac gibt ein Lebenszeichen. Hört das iPhone 4 s lang gar nichts, verbindet es neu; Multipeer selbst
    /// bemerkt einen Abriss erst nach 10–45 s. Ohne Verbindung sucht es alle 8 s frisch, falls eine Ansage verloren ging.
    private func beat() {
        if role == .host { return send(Self.ping, reliable: false) }
        let stale = heard.map { -$0.timeIntervalSinceNow > 4 } ?? (connected.isEmpty && -since.timeIntervalSinceNow > 8)
        if stale { start(keepFound: true) }
    }

    private func peerChanged(_ peer: MCPeerID, _ state: MCSessionState) {
        if role == .host, state != .notConnected { target = peer }   // wer sich hier verbindet, wurde gerade angenommen
        // Nur die aktuelle Gegenstelle zählt: Multipeer meldet jedes Gerät der Sitzung und auch das Ende abgelöster Verbindungen.
        guard peer == target else { return }
        switch state {
        case .connected:
            // Die Suche läuft absichtlich weiter: Soweit im macOS-Framework erkennbar, fordern nur Suche und Werbung das
            // Peer-to-Peer-WLAN an. Ob eine Verbindung ohne gemeinsames WLAN das Ende der Suche übersteht, ist nicht gemessen.
            connected = [peer]
            if role == .client { preferredHost = peer.displayName }
            onConnect?(peer)
        case .notConnected:
            let was = !connected.isEmpty
            connected = []; target = nil
            was ? onDisconnect?(peer) : onFailed?(peer)
            // Client: neu suchen, damit der Mac wieder gefunden und automatisch verbunden wird. Nach einem Abbruch sofort, nach
            // einem Fehlschlag erst beim nächsten beat(): Ein abgewiesenes Gerät fragt sonst 15-mal pro Sekunde an.
            if was, role == .client { start(keepFound: true) } else { since = .distantPast }
        default: break
        }
    }

    private func peerFound(_ peer: MCPeerID) {
        guard seen.insert(peer).inserted else { return }
        if !found.contains(peer) { found.append(peer) }
        if connected.isEmpty, target == peer || (target == nil && peer.displayName == preferredHost) { connect(peer) }
    }
}

extension Link: MCSessionDelegate {
    nonisolated public func session(_ session: MCSession, peer: MCPeerID, didChange state: MCSessionState) {
        Task { @MainActor in
            guard self.running, session === self.session else { return }   // Meldungen alter Sitzungen ignorieren
            self.peerChanged(peer, state)
        }
    }
    nonisolated public func session(_ session: MCSession, didReceive data: Data, fromPeer peer: MCPeerID) {
        Task { @MainActor in
            guard session === self.session else { return }
            if data == Self.ping || self.heard != nil { self.heard = .now }   // jede Nachricht zählt als Lebenszeichen
            if data != Self.ping { self.onReceive?(data, peer) }
        }
    }
    nonisolated public func session(_ session: MCSession, didReceive stream: InputStream, withName streamName: String, fromPeer peerID: MCPeerID) {}
    nonisolated public func session(_ session: MCSession, didStartReceivingResourceWithName resourceName: String, fromPeer peerID: MCPeerID, with progress: Progress) {}
    nonisolated public func session(_ session: MCSession, didFinishReceivingResourceWithName resourceName: String, fromPeer peerID: MCPeerID, at localURL: URL?, withError error: Error?) {}
}

extension Link: MCNearbyServiceAdvertiserDelegate {
    nonisolated public func advertiser(_ advertiser: MCNearbyServiceAdvertiser, didReceiveInvitationFromPeer peerID: MCPeerID, withContext context: Data?, invitationHandler: @escaping (Bool, MCSession?) -> Void) {
        nonisolated(unsafe) let reply = invitationHandler   // MC ruft das nur einmal auf, Thread egal
        Task { @MainActor in
            let ok = self.shouldAccept?(peerID, context) ?? true
            // Erst die alte Verbindung beenden: Sonst vernetzt Multipeer das iPhone mit seiner eigenen, noch nicht abgelaufenen,
            // und deren verspätete Pakete reißen die neue wieder ab.
            if ok, self.target != nil { self.hangUp() }
            if ok { self.target = peerID }
            reply(ok, ok ? self.session : nil)
        }
    }
}

extension Link: MCNearbyServiceBrowserDelegate {
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, foundPeer peerID: MCPeerID, withDiscoveryInfo info: [String: String]?) {
        Task { @MainActor in if browser === self.browser { self.peerFound(peerID) } }   // Meldungen alter Suchen ignorieren
    }
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, lostPeer peerID: MCPeerID) {
        Task { @MainActor in
            guard browser === self.browser else { return }
            self.seen.remove(peerID); self.found.removeAll { $0 == peerID }
        }
    }
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, didNotStartBrowsingForPeers error: Error) {
        Task { @MainActor in self.browseError = error.localizedDescription }
    }
}
