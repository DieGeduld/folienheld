import CoreGraphics

/// Folie auf dem Bildschirm: PowerPoint zeigt sie seitenrichtig eingepasst, mit schwarzen Rändern,
/// wenn Folie (z. B. 16:9) und Beamer (z. B. 4:3) nicht zusammenpassen.
public enum Letterbox {
    /// Bereich der Folie innerhalb von `screen` (gleiches Koordinatensystem).
    public static func slideRect(aspect: Double, in screen: CGRect) -> CGRect {
        guard aspect > 0, screen.width > 0, screen.height > 0 else { return screen }
        if screen.width / screen.height > aspect {   // Bildschirm breiter: Ränder links/rechts
            let w = screen.height * aspect
            return CGRect(x: screen.midX - w / 2, y: screen.minY, width: w, height: screen.height)
        }
        let h = screen.width / aspect                  // Bildschirm höher: Ränder oben/unten
        return CGRect(x: screen.minX, y: screen.midY - h / 2, width: screen.width, height: h)
    }

    /// Normierte Folienposition (0…1, oben links) → Punkt im Bildschirm (Ursprung oben links).
    public static func point(x: Double, y: Double, aspect: Double, in screen: CGRect) -> CGPoint {
        let r = slideRect(aspect: aspect, in: screen)
        return CGPoint(x: r.minX + min(max(x, 0), 1) * r.width, y: r.minY + min(max(y, 0), 1) * r.height)
    }
}
