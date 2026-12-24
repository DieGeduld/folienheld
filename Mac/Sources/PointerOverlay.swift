import AppKit
import SwiftUI
import RemoteKit

/// Laserpointer: randloses, durchsichtiges Fenster über der Bildschirmpräsentation auf dem Beamer.
/// Lässt alle Klicks durch und liegt über allen Fenstern, auch über PowerPoints Vollbild.
@MainActor
final class PointerOverlay {
    @Observable final class Model {
        var point: CGPoint?                        // Ziel = zuletzt empfangen; Fensterkoordinaten, Ursprung oben links
        var from: CGPoint?                         // Anzeigeposition beim Empfang, von hier gleitet der Punkt zum Ziel
        var since = Date.distantPast
        var trail: [(p: CGPoint, t: Date)] = []    // kurze Nachzieh-Spur
        var radius: CGFloat = 10
        var color = Color.red
        /// Gleitzeit: etwas länger als der Sendetakt (33 ms), damit stoßweise ankommende Punkte nicht springen.
        static let glide = 0.05

        func shown(at t: Date) -> CGPoint? {
            guard let p = point, let f = from else { return point }
            let k = min(1, t.timeIntervalSince(since) / Self.glide)
            return CGPoint(x: f.x + (p.x - f.x) * k, y: f.y + (p.y - f.y) * k)
        }
    }

    static let colors: [(name: String, color: Color)] = [("Rot", .red), ("Grün", .green), ("Blau", .blue), ("Gelb", .yellow), ("Magenta", .pink)]

    /// Bildschirm der Präsentation (vom ShowController ermittelt). Manuelle Wahl in der Menüleiste hat Vorrang.
    var autoScreen: NSScreen?
    var screen: NSScreen? {
        let manual = UserDefaults.standard.string(forKey: "pointerScreen") ?? ""
        return NSScreen.screens.first { $0.localizedName == manual } ?? autoScreen ?? NSScreen.main
    }
    var aspect = 16.0 / 9
    private let model = Model()
    private var window: NSWindow?
    private var expiry: Task<Void, Never>?
    static let trailSeconds = 0.25

    func move(x: Double, y: Double) {
        guard let screen else { return }
        let w = window ?? makeWindow()
        if w.frame != screen.frame { w.setFrame(screen.frame, display: false) }
        let p = Letterbox.point(x: x, y: y, aspect: aspect, in: CGRect(origin: .zero, size: screen.frame.size))
        let size = UserDefaults.standard.object(forKey: "pointerSize") as? Double ?? 1
        model.radius = screen.frame.height * 0.011 * size   // ~12 px bei 1080p und Größe 1
        let colorName = UserDefaults.standard.string(forKey: "pointerColor") ?? "Rot"
        model.color = Self.colors.first { $0.name == colorName }?.color ?? .red
        let now = Date.now
        let from = model.shown(at: now)   // nil beim ersten Punkt: direkt hin
        model.trail = model.trail.filter { -$0.t.timeIntervalSinceNow < Self.trailSeconds } + [(from ?? p, now)]
        model.from = from
        model.since = now
        model.point = p
        if !w.isVisible { w.orderFrontRegardless() }
        // Das iPhone sendet, solange der Finger liegt. Kommt 1 s nichts (Verbindung weg, Loslassen verloren), Punkt ausblenden.
        expiry?.cancel()
        expiry = Task { if (try? await Task.sleep(for: .seconds(1))) != nil { hide() } }
    }

    func hide() {
        model.point = nil
        model.trail = []
        window?.orderOut(nil)
    }

    private func makeWindow() -> NSWindow {
        let w = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        w.isOpaque = false
        w.backgroundColor = .clear
        w.hasShadow = false
        w.ignoresMouseEvents = true                      // Klicks gehen an PowerPoint durch
        w.level = .screenSaver                           // über PowerPoints Präsentationsfenster
        w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        w.contentView = NSHostingView(rootView: PointerView(model: model))
        window = w
        return w
    }

    /// Bildschirm zu einem Rechteck in globalen Koordinaten mit Ursprung oben links (wie AppleScript `bounds`).
    static func screen(containingTopLeftRect r: CGRect) -> NSScreen? {
        guard let primary = NSScreen.screens.first else { return nil }   // Bildschirm mit Menüleiste
        let center = CGPoint(x: r.midX, y: primary.frame.height - r.midY)
        return NSScreen.screens.first { $0.frame.contains(center) }
    }
}

private struct PointerView: View {
    let model: PointerOverlay.Model

    var body: some View {
        TimelineView(.animation(paused: model.point == nil)) { ctx in
            Canvas { g, _ in
                let r = model.radius
                for s in model.trail {
                    let fade = 1 - ctx.date.timeIntervalSince(s.t) / PointerOverlay.trailSeconds
                    guard fade > 0 else { continue }
                    let tr = r * (0.3 + 0.5 * fade)
                    g.fill(Circle().path(in: CGRect(x: s.p.x - tr, y: s.p.y - tr, width: 2 * tr, height: 2 * tr)),
                           with: .color(model.color.opacity(0.35 * fade)))
                }
                guard let p = model.shown(at: ctx.date) else { return }
                for (scale, alpha) in [(2.4, 0.15), (1.6, 0.3)] {   // Leuchten
                    let gr = r * scale
                    g.fill(Circle().path(in: CGRect(x: p.x - gr, y: p.y - gr, width: 2 * gr, height: 2 * gr)), with: .color(model.color.opacity(alpha)))
                }
                g.fill(Circle().path(in: CGRect(x: p.x - r, y: p.y - r, width: 2 * r, height: 2 * r)), with: .color(model.color))
                let c = r * 0.35
                g.fill(Circle().path(in: CGRect(x: p.x - c, y: p.y - c, width: 2 * c, height: 2 * c)), with: .color(.white.opacity(0.8)))
            }
        }
        .ignoresSafeArea()
    }
}
