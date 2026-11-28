// PDF -> JPEG je Seite, 1280 px breit. Aufruf: swift split.swift <pdf> <zielordner>
import PDFKit
import AppKit

let args = CommandLine.arguments
guard args.count == 3, let doc = PDFDocument(url: URL(fileURLWithPath: args[1])) else {
    print("Aufruf: swift split.swift <pdf> <zielordner>"); exit(1)
}
let width: CGFloat = 1280
for i in 0..<doc.pageCount {
    let page = doc.page(at: i)!
    let box = page.bounds(for: .mediaBox)
    let size = NSSize(width: width, height: (width * box.height / box.width).rounded())
    let img = page.thumbnail(of: size, for: .mediaBox)
    let rep = NSBitmapImageRep(data: img.tiffRepresentation!)!
    let jpg = rep.representation(using: .jpeg, properties: [.compressionFactor: 0.8])!
    try! jpg.write(to: URL(fileURLWithPath: args[2]).appendingPathComponent(String(format: "%03d.jpg", i + 1)))
}
print("Seiten: \(doc.pageCount)")
