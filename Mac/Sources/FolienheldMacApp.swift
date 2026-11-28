import SwiftUI
import RemoteKit

@main
struct FolienheldMacApp: App {
    private let show = ShowController()   // lebt so lange wie die App
    private let permissions = Permissions()

    init() {
        show.start()
        let permissions = permissions
        Task { @MainActor in   // Einrichtung zeigen, wenn beim Start etwas Wichtiges fehlt
            await permissions.refresh()
            if permissions.automation != .granted || !UserDefaults.standard.bool(forKey: "setupShown") {
                UserDefaults.standard.set(true, forKey: "setupShown")
                SetupWindow.show(permissions)
            }
        }
    }

    var body: some Scene {
        MenuBarExtra {
            StatusMenu(show: show, permissions: permissions)
        } label: {
            Image(systemName: show.link.connected.isEmpty ? "dot.radiowaves.left.and.right" : "iphone.radiowaves.left.and.right")
        }
        .menuBarExtraStyle(.window)
    }
}

struct StatusMenu: View {
    let show: ShowController
    let permissions: Permissions
    @AppStorage("pointerColor") private var pointerColor = "Rot"
    @AppStorage("pointerSize") private var pointerSize = 1.0
    @AppStorage("pointerScreen") private var pointerScreen = ""
    @AppStorage("requireCode") private var requireCode = true

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Folienheld").font(.headline)
            Divider()
            Label(phaseText, systemImage: "play.rectangle")
            if show.state.phase == .showing {
                Text("Folie \(show.state.slide) / \(show.state.count)"
                     + (show.state.steps > 0 ? " · Aufbau \(show.state.step)/\(show.state.steps)" : ""))
            }
            if show.state.preparing { Label("Folien werden vorbereitet …", systemImage: "hourglass") }
            Label(show.link.connected.isEmpty ? "Kein Gerät verbunden"
                  : show.link.connected.map(\.displayName).joined(separator: ", "),
                  systemImage: "iphone")
            if let e = show.lastError { Text(e).foregroundStyle(.red).font(.caption) }

            Divider()
            Toggle("Kopplungscode verlangen", isOn: $requireCode)
            if requireCode {
                HStack {
                    Text("Kopplungscode")
                    Spacer()
                    Text(show.code).font(.system(.title2, design: .monospaced).bold()).textSelection(.enabled)
                }
            } else {
                Text("Jedes Gerät in der Nähe kann sich verbinden (immer nur eines gleichzeitig).").font(.caption).foregroundStyle(.orange)
            }
            if !show.known.isEmpty {
                HStack {
                    Text("\(show.known.count) Gerät\(show.known.count == 1 ? "" : "e") gekoppelt").font(.caption).foregroundStyle(.secondary)
                    Spacer()
                    Button("Vergessen") { show.forgetDevices() }.controlSize(.small)
                }
            }

            Divider()
            Text("Laserpointer").font(.caption).foregroundStyle(.secondary)
            Picker("Farbe", selection: $pointerColor) {
                ForEach(PointerOverlay.colors, id: \.name) { Text($0.name).tag($0.name) }
            }
            HStack {
                Text("Größe")
                Slider(value: $pointerSize, in: 0.5...2.5)
            }
            Picker("Bildschirm", selection: $pointerScreen) {
                Text("Automatisch (Präsentation)").tag("")
                ForEach(NSScreen.screens, id: \.localizedName) { Text($0.localizedName).tag($0.localizedName) }
            }

            Divider()
            if !permissions.complete {
                Label("PowerPoint-Steuerung nicht erlaubt", systemImage: "exclamationmark.triangle").foregroundStyle(.orange)
            } else if !permissions.accessibility {
                Text("Tipp: Mit Bedienungshilfen springt Folienheld direkt zu Folien.").font(.caption).foregroundStyle(.secondary)
            }
            Button("Klassen und Mitarbeit …") { ClassesWindow.show(show.book) }
            Button("Einrichtung …") { SetupWindow.show(permissions) }
            Button("Beenden") { NSApplication.shared.terminate(nil) }
        }
        .padding()
        .frame(width: 300, alignment: .leading)
        .task { await permissions.refresh() }
    }

    private var phaseText: String {
        switch show.state.phase {
        case .noPowerPoint: "PowerPoint läuft nicht"
        case .noPresentation: "Keine Präsentation geöffnet"
        case .editing: "Bearbeitung: \(show.state.title)"
        case .showing: "Bildschirmpräsentation: \(show.state.title)"
        }
    }
}
