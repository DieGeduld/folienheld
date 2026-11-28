// Erzeugt das App-Symbol von Folienheld für iOS und macOS.
// Aufruf: swift Prototype/make-icon.swift   (aus dem Projektordner)
import AppKit

func draw(size: CGFloat, mac: Bool) -> NSBitmapImageRep {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size), pixelsHigh: Int(size), bitsPerSample: 8,
                               samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let s = size / 1024

    // Hintergrund: iOS vollflächig (System rundet ab), macOS als abgerundete Kachel mit Rand (Apple-Vorlage 824/1024)
    let bg = mac ? NSRect(x: 100 * s, y: 100 * s, width: 824 * s, height: 824 * s) : NSRect(x: 0, y: 0, width: size, height: size)
    let bgPath = mac ? NSBezierPath(roundedRect: bg, xRadius: 185 * s, yRadius: 185 * s) : NSBezierPath(rect: bg)
    NSGradient(starting: NSColor(red: 0.20, green: 0.35, blue: 0.92, alpha: 1),
               ending: NSColor(red: 0.47, green: 0.25, blue: 0.85, alpha: 1))!.draw(in: bgPath, angle: -60)

    // Folie (16:9), relativ zum Hintergrund
    let u = bg.width / 1024
    let slide = NSRect(x: bg.minX + 172 * u, y: bg.minY + 300 * u, width: 680 * u, height: 383 * u)
    let shadow = NSShadow(); shadow.shadowColor = .black.withAlphaComponent(0.25); shadow.shadowBlurRadius = 30 * u
    shadow.shadowOffset = NSSize(width: 0, height: -12 * u)
    NSGraphicsContext.saveGraphicsState(); shadow.set()
    NSColor.white.setFill(); NSBezierPath(roundedRect: slide, xRadius: 28 * u, yRadius: 28 * u).fill()
    NSGraphicsContext.restoreGraphicsState()

    // Titel- und Textzeilen auf der Folie
    NSColor(red: 0.20, green: 0.35, blue: 0.92, alpha: 1).setFill()
    NSBezierPath(roundedRect: NSRect(x: slide.minX + 60 * u, y: slide.maxY - 105 * u, width: 360 * u, height: 46 * u), xRadius: 23 * u, yRadius: 23 * u).fill()
    NSColor(white: 0.82, alpha: 1).setFill()
    for (i, w) in [480.0, 400, 300].enumerated() {
        NSBezierPath(roundedRect: NSRect(x: slide.minX + 60 * u, y: slide.maxY - (185 + Double(i) * 62) * u, width: w * u, height: 30 * u), xRadius: 15 * u, yRadius: 15 * u).fill()
    }

    // Laserpunkt mit Leuchten, rechts unten auf der Folie
    let c = NSPoint(x: slide.maxX - 120 * u, y: slide.minY + 110 * u)
    for (r, a) in [(95.0, 0.15), (62.0, 0.3), (38.0, 1.0)] {
        NSColor(red: 1, green: 0.18, blue: 0.2, alpha: a).setFill()
        NSBezierPath(ovalIn: NSRect(x: c.x - r * u, y: c.y - r * u, width: 2 * r * u, height: 2 * r * u)).fill()
    }
    NSColor.white.withAlphaComponent(0.85).setFill()
    NSBezierPath(ovalIn: NSRect(x: c.x - 13 * u, y: c.y - 13 * u, width: 26 * u, height: 26 * u)).fill()

    NSGraphicsContext.restoreGraphicsState()
    return rep
}

func write(_ rep: NSBitmapImageRep, _ path: String) {
    try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: path))
}

let fm = FileManager.default
// iOS: ein 1024er-Bild, ohne Transparenz
let iosDir = "iOS/Assets.xcassets/AppIcon.appiconset"
try! fm.createDirectory(atPath: iosDir, withIntermediateDirectories: true)
write(draw(size: 1024, mac: false), "\(iosDir)/icon-1024.png")
try! """
{"images":[{"idiom":"universal","platform":"ios","size":"1024x1024","filename":"icon-1024.png"}],"info":{"author":"xcode","version":1}}
""".write(toFile: "\(iosDir)/Contents.json", atomically: true, encoding: .utf8)

// macOS: alle Größen
let macDir = "Mac/Assets.xcassets/AppIcon.appiconset"
try! fm.createDirectory(atPath: macDir, withIntermediateDirectories: true)
var images: [String] = []
for pt in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let name = "icon-\(pt)@\(scale)x.png"
        write(draw(size: CGFloat(pt * scale), mac: true), "\(macDir)/\(name)")
        images.append(#"{"idiom":"mac","size":"\#(pt)x\#(pt)","scale":"\#(scale)x","filename":"\#(name)"}"#)
    }
}
try! #"{"images":[\#(images.joined(separator: ","))],"info":{"author":"xcode","version":1}}"#
    .write(toFile: "\(macDir)/Contents.json", atomically: true, encoding: .utf8)
for dir in ["iOS/Assets.xcassets", "Mac/Assets.xcassets"] {
    try! #"{"info":{"author":"xcode","version":1}}"#.write(toFile: "\(dir)/Contents.json", atomically: true, encoding: .utf8)
}
print("Symbole erzeugt")
