import SwiftUI
import RemoteKit

@main
struct FolienheldApp: App {
    @State private var client = Client()
    @Environment(\.scenePhase) private var phase

    var body: some Scene {
        WindowGroup {
            Group {
                if client.online || client.reconnecting { RemoteView(client: client) } else { MacList(client: client) }
            }
            // iOS trennt bei Sperre/App-Wechsel; beim Zurückkommen neu suchen und automatisch verbinden. Kontrollzentrum und
            // Hinweise machen die App nur kurz inaktiv, da steht die Verbindung noch und darf nicht neu starten.
            .onChange(of: phase, initial: true) { _, p in
                if p == .active, !client.online { client.link.start() } else if p == .background { client.link.stop() }
            }
            // Während der Präsentation keine automatische Sperre; danach wieder normal.
            .onChange(of: client.state?.phase == .showing && client.online, initial: true) { _, on in
                UIApplication.shared.isIdleTimerDisabled = on
            }
        }
    }
}

struct MacList: View {
    @Bindable var client: Client
    @State private var waitedLong = false
    @State private var code = ""

    var body: some View {
        NavigationStack {
            List {
                Section {
                    if client.link.found.isEmpty { Label { Text("Suche Macs …").foregroundStyle(.secondary) } icon: { ProgressView() } }
                    ForEach(client.link.found, id: \.self) { peer in
                        Button { client.select(peer) } label: {
                            HStack {
                                Label(peer.displayName, systemImage: "laptopcomputer")
                                Spacer()
                                if client.link.connecting { ProgressView() }
                            }
                        }
                        .contextMenu { Button("Mit Code verbinden", systemImage: "number") { client.codeFor = peer } }
                        .swipeActions { Button("Code") { client.codeFor = peer } }
                    }
                } footer: {
                    Text("Am Mac muss Folienheld laufen, und beide Geräte brauchen eingeschaltetes WLAN.")
                }
                if let e = client.link.browseError { Text(e).foregroundStyle(.red) }
                if let e = client.pairingError { Text(e).foregroundStyle(.orange) }
                // ponytail: iOS meldet eine abgelehnte Erlaubnis nicht; nach 8 s ohne Fund zeigen wir den Hinweis.
                if waitedLong && client.link.found.isEmpty { LocalNetworkHint() }
                Section {
                    Button("Ohne Mac ausprobieren", systemImage: "play.rectangle") { client.startDemo() }
                } footer: {
                    Text("Eine Beispiel-Präsentation mit Notizen, Laserpointer und Sitzplan.")
                }
                Section {
                    Link(destination: Site.home) { Label("Mac-App und Hilfe", systemImage: "arrow.down.circle") }
                    Link(destination: Site.privacy) { Label("Datenschutz", systemImage: "hand.raised") }
                } footer: {
                    Text("Die Mac-App ist kostenlos und steuert PowerPoint.")
                }
            }
            .navigationTitle("Mac wählen")
            .task { try? await Task.sleep(for: .seconds(8)); waitedLong = true }
            .alert("Kopplungscode", isPresented: Binding(get: { client.codeFor != nil }, set: { if !$0 { client.codeFor = nil } })) {
                TextField("4 Ziffern", text: $code).keyboardType(.numberPad)
                Button("Verbinden") { if let p = client.codeFor { client.submit(code: code, for: p) }; code = "" }
                Button("Abbrechen", role: .cancel) { code = "" }
            } message: {
                Text("Den Code zeigt Folienheld in der Menüleiste von „\(client.codeFor?.displayName ?? "")“.")
            }
        }
    }
}

struct LocalNetworkHint: View {
    var body: some View {
        Section("Kein Mac gefunden") {
            Text("Folienheld braucht die Erlaubnis für das **lokale Netzwerk**, um deinen Mac zu finden. Hast du sie beim ersten Start abgelehnt, schalte sie in den Einstellungen unter Folienheld → Lokales Netzwerk ein.")
            Button("Einstellungen öffnen") { UIApplication.shared.open(URL(string: UIApplication.openSettingsURLString)!) }
        }
    }
}

