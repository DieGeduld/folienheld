@preconcurrency import MultipeerConnectivity
import Observation

/// Multipeer-Verbindung für beide Seiten. Der Mac wirbt (host), das iPhone sucht (client).
/// Multipeer wählt selbst zwischen WLAN, Peer-to-Peer-WLAN und Bluetooth; verschlüsselt ist Pflicht.
@MainActor @Observable
public final class Link: NSObject {
    public enum Role: Sendable { case host, client }
    public static let serviceType = "folienheld"   // muss zu NSBonjourServices passen

    public let role: Role
    public private(set) var found: [MCPeerID] = []
    public private(set) var connected: [MCPeerID] = []
    public private(set) var connecting = false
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

    @ObservationIgnored private let me: MCPeerID
    @ObservationIgnored private var session: MCSession
    @ObservationIgnored private var advertiser: MCNearbyServiceAdvertiser?
    @ObservationIgnored private var browser: MCNearbyServiceBrowser?
    @ObservationIgnored private var running = false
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
        session = MCSession(peer: me, securityIdentity: nil, encryptionPreference: .required)
        session.delegate = self
        connected = []; connecting = false; browseError = nil
        if !keepFound { found = [] }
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
    }

    public func stop() {
        running = false
        advertiser?.stopAdvertisingPeer(); advertiser = nil
        browser?.stopBrowsingForPeers(); browser = nil
        session.disconnect()
    }

    public func connect(_ peer: MCPeerID) {
        connecting = true
        browser?.invitePeer(peer, to: session, withContext: inviteContext?(peer), timeout: 10)
    }

    /// reliable: Befehle und Stand (in Reihenfolge, mit Wiederholung). unreliable: Laserpointer.
    public func send(_ data: Data, reliable: Bool = true) {
        guard !session.connectedPeers.isEmpty else { return }
        try? session.send(data, toPeers: session.connectedPeers, with: reliable ? .reliable : .unreliable)
    }

    // MARK: Ereignisse (auf dem Main Actor)

    private func peerChanged(_ peer: MCPeerID, _ state: MCSessionState) {
        let wasConnecting = connecting && !connected.contains(peer)
        connected = session.connectedPeers
        connecting = (state == .connecting)
        if state == .connected { preferredHost = peer.displayName; onConnect?(peer) }
        if state == .notConnected { wasConnecting ? onFailed?(peer) : onDisconnect?(peer) }
        // Client: nach Abbruch neu suchen, damit der Mac wieder gefunden und automatisch verbunden wird.
        if state == .notConnected, role == .client, running, connected.isEmpty { start(keepFound: true) }
    }

    private func peerFound(_ peer: MCPeerID) {
        if !found.contains(peer) { found.append(peer) }
        if connected.isEmpty, !connecting, peer.displayName == preferredHost { connect(peer) }
    }
}

extension Link: MCSessionDelegate {
    nonisolated public func session(_ session: MCSession, peer: MCPeerID, didChange state: MCSessionState) {
        Task { @MainActor in
            guard session === self.session else { return }   // Meldungen alter Sitzungen ignorieren
            self.peerChanged(peer, state)
        }
    }
    nonisolated public func session(_ session: MCSession, didReceive data: Data, fromPeer peer: MCPeerID) {
        Task { @MainActor in self.onReceive?(data, peer) }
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
            reply(ok, ok ? self.session : nil)
        }
    }
}

extension Link: MCNearbyServiceBrowserDelegate {
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, foundPeer peerID: MCPeerID, withDiscoveryInfo info: [String: String]?) {
        Task { @MainActor in self.peerFound(peerID) }
    }
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, lostPeer peerID: MCPeerID) {
        Task { @MainActor in self.found.removeAll { $0 == peerID } }
    }
    nonisolated public func browser(_ browser: MCNearbyServiceBrowser, didNotStartBrowsingForPeers error: Error) {
        Task { @MainActor in self.browseError = error.localizedDescription }
    }
}
