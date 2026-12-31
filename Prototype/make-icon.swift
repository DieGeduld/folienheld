// Erzeugt das App-Symbol von Folienheld für iPhone, Mac, Windows und die Webseite.
// Aufruf: swift Prototype/make-icon.swift   (aus dem Projektordner)
// Gezeichnet ist es in symbol.svg. Klein verschwimmt das, dafür gibt es symbol-32.svg und symbol-16.svg. Android zeichnet es selbst, in
// AlleSysteme/Handy.Android/Resources/drawable/zeichen.xml, und das Symbol in der Menüleiste des Mac ist ein eigenes, in MacDesktop.cs.
import AppKit

enum Shape { case square, tile, mac }   // volle Fläche, das iPhone rundet selbst ab | abgerundet | dazu ein Rand, nach Apples Vorlage 824 von 1024

func draw(_ size: Int, _ shape: Shape) -> CGContext {
    // sRGB, sonst rechnete macOS die Farben für den eigenen Bildschirm um. Ohne Durchsichtigkeit, wo Apple keine will.
    let context = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8, bytesPerRow: size * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                            bitmapInfo: (shape == .square ? CGImageAlphaInfo.noneSkipLast : .premultipliedLast).rawValue)!
    let margin = shape == .mac ? CGFloat(size) * 100 / 1024 : 0
    let tile = CGRect(x: 0, y: 0, width: size, height: size).insetBy(dx: margin, dy: margin)
    if shape != .square {
        let round = tile.width * 185 / 824
        context.addPath(CGPath(roundedRect: tile, cornerWidth: round, cornerHeight: round, transform: nil))
        context.clip()
    }
    let name = tile.width <= 16 ? "symbol-16" : tile.width <= 32 ? "symbol-32" : "symbol"
    NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
    NSImage(contentsOfFile: "Prototype/\(name).svg")!.draw(in: tile)
    return context
}

func png(_ size: Int, _ shape: Shape) -> Data {
    NSBitmapImageRep(cgImage: draw(size, shape).makeImage()!).representation(using: .png, properties: [:])!
}

/// Mehrere Größen in einer Datei, wie Windows sie will: die große als PNG, die kleinen als Bitmap mit 32 Bit, von unten nach oben und mit leerer Maske.
func ico(_ sizes: [Int]) -> Data {
    func number(_ value: Int, _ bytes: Int) -> [UInt8] { (0..<bytes).map { UInt8(value >> ($0 * 8) & 255) } }
    let pictures = sizes.map { size -> Data in
        if size == 256 { return png(size, .tile) }
        let context = draw(size, .tile), pixels = context.data!.assumingMemoryBound(to: UInt8.self), mask = (size + 31) / 32 * 4 * size
        defer { withExtendedLifetime(context) {} }   // Die Pixel gehören der Zeichenfläche und wären sonst mitten in der Arbeit weg.
        var picture = Data([40, size, size * 2].flatMap { number($0, 4) } + number(1, 2) + number(32, 2))
        picture += [0, size * size * 4 + mask, 0, 0, 0, 0].flatMap { number($0, 4) }
        for y in (0..<size).reversed() {
            for x in 0..<size {
                let p = pixels + (y * size + x) * 4, alpha = Int(p[3])
                // Das Bild hat die Farben schon mit der Durchsichtigkeit verrechnet, Windows will sie unverrechnet.
                picture += [2, 1, 0].map { alpha == 0 ? 0 : UInt8(min(255, (Int(p[$0]) * 255 + alpha / 2) / alpha)) } + [p[3]]
            }
        }
        return picture + Data(count: mask)
    }
    var file = Data(number(0, 2) + number(1, 2) + number(sizes.count, 2)), start = 6 + 16 * sizes.count
    for (size, picture) in zip(sizes, pictures) {
        file += number(size % 256, 1) + number(size % 256, 1) + [0, 0] + number(1, 2) + number(32, 2) + number(picture.count, 4) + number(start, 4)
        start += picture.count
    }
    return pictures.reduce(file, +)
}

func write(_ data: Data, _ path: String) { try! data.write(to: URL(fileURLWithPath: path)) }

write(png(1024, .square), "iOS/Assets.xcassets/AppIcon.appiconset/icon-1024.png")
for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] { write(png(points * scale, .mac), "Mac/Assets.xcassets/AppIcon.appiconset/icon-\(points)@\(scale)x.png") }
}
let sizes = [16, 20, 24, 32, 40, 48, 64, 256], windows = ico(sizes)
precondition(NSImage(data: windows)?.representations.map(\.pixelsWide).sorted() == sizes, "Die Datei für Windows ist nicht lesbar.")
write(windows, "AlleSysteme/Rechner/Folienheld.ico")
write(png(256, .square), "docs/icon.png")
// Im Reiter des Browsers ist es 16 oder 32 Pixel groß, daher die Zeichnung für die kleinen.
write(png(32, .tile), "docs/favicon.png")
print("Symbole erzeugt")
