import AppKit
import Carbon.HIToolbox

/// Ruft den Handler `perform` aus ppt.applescript auf. Alle Aufrufe laufen nacheinander auf einer
/// eigenen Queue, damit ein hängendes PowerPoint nie die Oberfläche blockiert.
nonisolated final class PowerPoint: @unchecked Sendable {
    struct Failure: Error, LocalizedError { let errorDescription: String? }

    private let queue = DispatchQueue(label: "powerpoint")
    private var script: NSAppleScript?   // nur auf `queue` benutzt

    func call(_ args: String...) async throws -> String {
        try await withCheckedThrowingContinuation { cont in
            queue.async { cont.resume(with: Result { try self.perform(args) }) }
        }
    }

    private func perform(_ args: [String]) throws -> String {
        if script == nil {
            // Xcode übersetzt .applescript beim Bauen zu .scpt; beide Formen lädt NSAppleScript.
            guard let url = Bundle.main.url(forResource: "ppt", withExtension: "scpt")
                    ?? Bundle.main.url(forResource: "ppt", withExtension: "applescript")
            else { throw Failure(errorDescription: "ppt-Skript fehlt im App-Bundle") }
            script = NSAppleScript(contentsOf: url, error: nil)
            var err: NSDictionary?
            guard script?.compileAndReturnError(&err) == true else { script = nil; throw Failure(errorDescription: "Skript: \(err ?? [:])") }
        }
        let list = NSAppleEventDescriptor.list()
        for (i, a) in args.enumerated() { list.insert(NSAppleEventDescriptor(string: a), at: i + 1) }
        let params = NSAppleEventDescriptor.list()
        params.insert(list, at: 1)

        let event = NSAppleEventDescriptor(eventClass: AEEventClass(kASAppleScriptSuite), eventID: AEEventID(kASSubroutineEvent),
                                           targetDescriptor: .currentProcess(), returnID: AEReturnID(kAutoGenerateReturnID),
                                           transactionID: AETransactionID(kAnyTransactionID))
        event.setDescriptor(NSAppleEventDescriptor(string: "perform"), forKeyword: AEKeyword(keyASSubroutineName))
        event.setDescriptor(params, forKeyword: keyDirectObject)

        var err: NSDictionary?
        let result = script!.executeAppleEvent(event, error: &err)
        if let err { throw Failure(errorDescription: err[NSAppleScript.errorMessage] as? String ?? "\(err)") }
        return result.stringValue ?? ""
    }

    // MARK: Direkter Sprung per Tastendruck (Ziffern + Enter), braucht Bedienungshilfen.

    static var canType: Bool { AXIsProcessTrusted() }
    static func askForAccessibility() {
        AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
    }

    /// Tippt die Foliennummer in die laufende Show. PowerPoint braucht ~150 ms zwischen den Tasten.
    func typeSlideNumber(_ n: Int) async {
        guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: "com.microsoft.Powerpoint").first else { return }
        app.activate()
        try? await Task.sleep(for: .milliseconds(150))
        let digits: [Character: Int] = ["0": kVK_ANSI_0, "1": kVK_ANSI_1, "2": kVK_ANSI_2, "3": kVK_ANSI_3, "4": kVK_ANSI_4,
                                        "5": kVK_ANSI_5, "6": kVK_ANSI_6, "7": kVK_ANSI_7, "8": kVK_ANSI_8, "9": kVK_ANSI_9]
        for key in String(n).compactMap({ digits[$0] }) + [kVK_Return] {
            for down in [true, false] {
                CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(key), keyDown: down)?.postToPid(app.processIdentifier)
            }
            try? await Task.sleep(for: .milliseconds(150))
        }
    }
}
