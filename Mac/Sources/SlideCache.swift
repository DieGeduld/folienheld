import AppKit
import CryptoKit
import PDFKit

/// Folienbilder als JPEG (1280 px breit) im Zwischenspeicher des Macs, je Präsentationsstand ein Ordner.
nonisolated enum SlideCache {
    /// PowerPoint ist sandboxed: ohne Dialog schreibt es nur in seinen eigenen Container.
    static let outbox = FileManager.default.homeDirectoryForCurrentUser
        .appending(path: "Library/Containers/com.microsoft.Powerpoint/Data/Library/Caches/Folienheld")
    static let root = URL.cachesDirectory.appending(path: "Folienheld")

    /// Stabile Kennung für einen Präsentationsstand (Pfad + Änderungsdatum + Folienzahl).
    static func id(for key: String) -> String {
        SHA256.hash(data: Data(key.utf8)).prefix(8).map { String(format: "%02x", $0) }.joined()
    }

    static func file(_ id: String, _ slide: Int) -> URL { root.appending(path: "\(id)/\(String(format: "%03d", slide)).jpg") }

    static func isComplete(_ id: String, count: Int) -> Bool {
        count > 0 && (1...count).allSatisfy { FileManager.default.fileExists(atPath: file(id, $0).path) }
    }

    /// Zerlegt das PDF von PowerPoint (nur sichtbare Folien) in JPEGs. Liefert die Seitenzahl.
    static func split(pdf: URL, id: String) throws -> Int {
        guard let doc = PDFDocument(url: pdf) else { throw PowerPoint.Failure(errorDescription: "PDF-Export unlesbar") }
        try FileManager.default.createDirectory(at: root.appending(path: id), withIntermediateDirectories: true)
        let width: CGFloat = 1280
        for i in 0..<doc.pageCount {
            let page = doc.page(at: i)!
            let box = page.bounds(for: .mediaBox)
            let img = page.thumbnail(of: NSSize(width: width, height: (width * box.height / box.width).rounded()), for: .mediaBox)
            guard let tiff = img.tiffRepresentation, let rep = NSBitmapImageRep(data: tiff),
                  let jpg = rep.representation(using: .jpeg, properties: [.compressionFactor: 0.75]) else { continue }
            try jpg.write(to: file(id, i + 1))
        }
        return doc.pageCount
    }

    /// Seitenverhältnis aus dem ersten Bild (16:9, 4:3 …).
    static func aspect(_ id: String) -> Double {
        guard let rep = NSImageRep(contentsOf: file(id, 1)), rep.pixelsHigh > 0 else { return 16.0 / 9 }
        return Double(rep.pixelsWide) / Double(rep.pixelsHigh)
    }

    /// Alte Stände wegräumen, nur der aktuelle bleibt.
    static func prune(keeping id: String) {
        let dirs = (try? FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)) ?? []
        for d in dirs where d.lastPathComponent != id { try? FileManager.default.removeItem(at: d) }
    }
}
