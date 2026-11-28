import AppKit
import ServiceManagement
import SwiftUI

/// Berechtigungen prüfen und anfragen. Ohne Automatisierung geht nichts; Bedienungshilfen nur für den direkten Sprung.
@MainActor @Observable
final class Permissions {
    enum Status { case granted, denied, notAsked, powerPointNotRunning }
    private(set) var automation = Status.notAsked
    private(set) var accessibility = false
    static let testedVersion = "16.114"

    var powerPointVersion: String? {
        NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.microsoft.Powerpoint")
            .flatMap { Bundle(url: $0)?.infoDictionary?["CFBundleShortVersionString"] as? String }
    }
    /// Nur die Automatisierung ist Pflicht; Bedienungshilfen sind optional (direkter Sprung).
    var complete: Bool { automation == .granted }

    func refresh(ask: Bool = false) async {
        accessibility = PowerPoint.canType
        let status = await Task.detached { Self.automationStatus(ask: ask) }.value
        automation = switch status {
        case noErr: .granted
        case OSStatus(errAEEventNotPermitted): .denied
        case OSStatus(procNotFound): .powerPointNotRunning
        default: .notAsked
        }
    }

    /// Fragt macOS, ob wir PowerPoint per Apple Events steuern dürfen (ask = Abfrage-Dialog zeigen).
    nonisolated private static func automationStatus(ask: Bool) -> OSStatus {
        let target = NSAppleEventDescriptor(bundleIdentifier: "com.microsoft.Powerpoint")
        return AEDeterminePermissionToAutomateTarget(target.aeDesc, typeWildCard, typeWildCard, ask)
    }

    static func openSettings(_ pane: String) {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane)")!)
    }
}

struct SetupView: View {
    let permissions: Permissions
    @State private var launchAtLogin = SMAppService.mainApp.status == .enabled

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Folienheld einrichten").font(.title2.bold())
            Text("Einmalig nötig, damit der Mac PowerPoint für dein iPhone oder iPad steuern kann.")
                .foregroundStyle(.secondary)

            step(1, "PowerPoint steuern (Automatisierung)", ok: permissions.automation == .granted,
                 detail: automationDetail) {
                Button("Erlauben …") { Task { await permissions.refresh(ask: true) } }
                    .disabled(permissions.automation == .powerPointNotRunning)
                if permissions.automation == .denied {
                    Button("Systemeinstellungen") { Permissions.openSettings("Privacy_Automation") }
                }
            }
            step(2, "Direkt zu einer Folie springen (Bedienungshilfen)", ok: permissions.accessibility,
                 detail: "Optional. Ohne diese Freigabe läuft ein Sprung sichtbar durch alle Folien.") {
                Button("Erlauben …") { PowerPoint.askForAccessibility() }
            }
            step(3, "iPhone verbinden", ok: true,
                 detail: "Beim ersten Mal den Code aus der Menüleiste am iPhone eingeben. Fragt macOS nach dem lokalen Netzwerk, bitte erlauben.") {}

            Toggle("Beim Anmelden automatisch starten", isOn: $launchAtLogin)
                .onChange(of: launchAtLogin) { _, on in
                    try? on ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister()
                }
            if let v = permissions.powerPointVersion {
                Text("PowerPoint \(v)" + (v.hasPrefix(Permissions.testedVersion) ? "" : " – getestet wurde \(Permissions.testedVersion). Wenn etwas nicht klappt, liegt es eventuell an der Version."))
                    .font(.caption).foregroundStyle(.secondary)
            } else {
                Text("PowerPoint ist nicht installiert.").foregroundStyle(.red)
            }
        }
        .padding(24)
        .frame(width: 480, height: 560, alignment: .topLeading)
        .task {   // Status laufend aktualisieren, solange das Fenster offen ist
            while !Task.isCancelled {
                await permissions.refresh()
                try? await Task.sleep(for: .seconds(1))
            }
        }
    }

    private var automationDetail: String {
        switch permissions.automation {
        case .granted: "Erteilt."
        case .denied: "Abgelehnt. In den Systemeinstellungen unter Datenschutz → Automation bei Folienheld „Microsoft PowerPoint“ einschalten."
        case .notAsked: "Noch nicht gefragt."
        case .powerPointNotRunning: "Bitte zuerst PowerPoint öffnen."
        }
    }

    private func step(_ n: Int, _ title: String, ok: Bool, detail: String, @ViewBuilder actions: () -> some View) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: ok ? "checkmark.circle.fill" : "\(n).circle").font(.title2).foregroundStyle(ok ? .green : .secondary)
            VStack(alignment: .leading, spacing: 4) {
                Text(title).bold()
                Text(detail).font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                if !ok { HStack { actions() } }
            }
        }
    }
}

/// Eigenes Fenster für die Einrichtung (Menüleisten-Apps haben sonst keins).
@MainActor
enum SetupWindow {
    private static var window: NSWindow?

    static func show(_ permissions: Permissions) {
        if window == nil {
            // Feste Größe: Passt sich das Fenster laufend dem Inhalt an, während der Status sich jede Sekunde
            // ändert, bricht AppKit mit einer Layout-Ausnahme ab (Absturz vom 25.11.).
            let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 480, height: 560), styleMask: [.titled, .closable], backing: .buffered, defer: false)
            let host = NSHostingView(rootView: SetupView(permissions: permissions))
            host.sizingOptions = []
            w.contentView = host
            w.title = "Folienheld"
            w.isReleasedWhenClosed = false
            window = w
        }
        window?.center()
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }
}
