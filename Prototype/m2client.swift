// Abnahmetest M2 ohne iPhone: verhält sich wie die iOS-App (gleicher RemoteKit-Code).
// Bauen: swiftc -parse-as-library -o /tmp/m2client Shared/Sources/RemoteKit/*.swift Prototype/m2client.swift
// Voraussetzung: Mac-App läuft, Bildschirmpräsentation läuft.
import Foundation

@main struct M2Client {
    @MainActor static func main() async {
        let link = Link(role: .client, name: CommandLine.arguments.first { $0.hasPrefix("name=") }.map { String($0.dropFirst(5)) } ?? "m2client")
        var state: ShowState?
        var received = 0
        var deck: DeckInfo?
        var images: [Int: Int] = [:]   // Folie → Bytes
        var classes: [SeatingPlan] = [], today: [String: [String: Int]] = [:], classUpdates = 0
        link.onReceive = { data, _ in
            switch Wire.decode(HostMessage.self, data) {
            case .state(let s)?: state = s; received += 1
            case .deck(let d)?: deck = d
            case .image(_, let n, let jpeg)?: images[n] = jpeg.count
            case .classes(let c, let t)?: classes = c; today = t; classUpdates += 1
            default: break
            }
        }
        // M5: Kopplung. Aufruf mit code=1234 für die erste Verbindung, danach reicht der Token.
        let code = CommandLine.arguments.first { $0.hasPrefix("code=") }.map { String($0.dropFirst(5)) }
        let token = CommandLine.arguments.first { $0.hasPrefix("token=") }.map { String($0.dropFirst(6)) } ?? "m2client-token"
        link.inviteContext = { _ in Wire.encode(Hello(token: token, code: code)) }
        link.onFailed = { _ in print("abgelehnt"); exit(2) }
        link.start()

        func wait(_ seconds: Double) async -> Bool {   // auf nächste Stand-Meldung warten (1-ms-Takt)
            let n = received, t = Date()
            while received == n {
                if Date().timeIntervalSince(t) > seconds { return false }
                try? await Task.sleep(for: .milliseconds(1))
            }
            return true
        }
        func send(_ c: Command) { link.send(Wire.encode(c)) }

        print("Suche Mac …")
        let t0 = Date()
        while link.found.isEmpty, Date().timeIntervalSince(t0) < 15 { try? await Task.sleep(for: .milliseconds(100)) }
        guard let mac = link.found.first else { print("FAIL kein Mac gefunden"); exit(1) }
        if link.connected.isEmpty, !link.connecting { link.connect(mac) }   // sonst verbindet Link schon von selbst
        guard await wait(10), let s0 = state else { print("FAIL keine Verbindung/kein Stand"); exit(1) }
        print("verbunden mit \(mac.displayName) nach \(Int(Date().timeIntervalSince(t0) * 1000)) ms: \(s0)")
        if CommandLine.arguments.contains("pair") { print("angenommen"); exit(0) }
        if CommandLine.arguments.contains("reopen") {   // App 10× kurz schließen und öffnen: Zeit bis zum nächsten Stand vom Mac
            var times: [Int] = []
            for _ in 0..<10 {
                link.stop()
                try? await Task.sleep(for: .milliseconds(500))
                let t = Date()
                link.start()
                guard await wait(10) else { print("FAIL nicht wieder verbunden"); exit(1) }
                times.append(Int(Date().timeIntervalSince(t) * 1000))
            }
            print("reopen: Median \(times.sorted()[5]) ms, Max \(times.max()!) ms"); exit(0)
        }
        if CommandLine.arguments.contains("mark") {   // Mitarbeit: 3× Plus, 1× zurück, Stand vom Mac prüfen
            try? await Task.sleep(for: .milliseconds(500))
            guard let p = classes.first, let who = p.students.first else { print("FAIL keine Klasse"); exit(1) }
            print("Klassen: \(classes.map(\.name)), \(p.rows)×\(p.cols), markiere \(who)")
            for d in [1, 1, 1, -1] {
                let n = classUpdates
                let t = Date()
                send(.mark(plan: p.id, student: who, delta: d))
                while classUpdates == n { try? await Task.sleep(for: .milliseconds(1)) }
                print("delta \(d): \(today[p.id]?[who] ?? 0) → \(Participation.symbol(today[p.id]?[who] ?? 0)) nach \(Int(Date().timeIntervalSince(t) * 1000)) ms")
            }
            exit(today[p.id]?[who] == 2 ? 0 : 1)
        }
        if CommandLine.arguments.contains("pointer") {   // M4: Kreis zeichnen, 30 Updates/s, 4 s lang
            let t = Date()
            while Date().timeIntervalSince(t) < 4 {
                let a = Date().timeIntervalSince(t) * 2 * .pi / 2
                link.send(Wire.encode(Command.pointer(x: 0.5 + 0.3 * cos(a), y: 0.5 + 0.3 * sin(a))), reliable: false)
                try? await Task.sleep(for: .milliseconds(33))
            }
            print("pointer: 4 s gezeichnet"); fflush(stdout)
            for _ in 0..<60 {   // Punkt bleibt stehen, solange der Finger liegt: Das iPhone sendet weiter
                link.send(Wire.encode(Command.pointer(x: 0.8, y: 0.5)), reliable: false)
                try? await Task.sleep(for: .milliseconds(33))
            }
            link.send(Wire.encode(Command.pointerUp))
            try? await Task.sleep(for: .milliseconds(500))
            print("pointerUp gesendet"); exit(0)
        }

        // M3: Folienliste mit Notizen, dann alle Bilder anfordern und Übertragungszeit messen
        let td = Date()
        while deck == nil, Date().timeIntervalSince(td) < 30 { try? await Task.sleep(for: .milliseconds(10)) }
        guard let d = deck else { print("FAIL keine Folienliste"); exit(1) }
        print("Folienliste: \(d.count) Folien, Seitenverhältnis \(String(format: "%.3f", d.aspect)), Notizen bei \(d.notes.filter { !$0.isEmpty }.count)")
        print("Notiz 1: \(d.notes[0].debugDescription)")
        let ti = Date()
        link.send(Wire.encode(Command.needImages(deck: d.id, slides: Array(1...d.count))))
        while images.count < d.count, Date().timeIntervalSince(ti) < 30 { try? await Task.sleep(for: .milliseconds(5)) }
        print("Bilder: \(images.count)/\(d.count) in \(Int(Date().timeIntervalSince(ti) * 1000)) ms, \(images.values.reduce(0, +) / 1024) KB")
        guard s0.phase == .showing else { print("(keine Bildschirmpräsentation, Blättertest übersprungen)"); exit(0) }

        var rtt: [Int] = []   // requestState: Funk + ein Statuslesen, ohne Blättern
        for _ in 0..<20 { let t = Date(); send(.requestState); if await wait(3) { rtt.append(Int(Date().timeIntervalSince(t) * 1000)) } }
        print("requestState: Median \(rtt.sorted()[rtt.count / 2]) ms, Max \(rtt.max()!) ms")

        send(.goTo(1)); _ = await wait(5)
        var times: [Int] = [], fails = 0, expect = (slide: 1, step: 0)
        for i in 0..<50 {
            let fwd = i % 5 != 4   // vier vor, einer zurück
            let t = Date()
            send(fwd ? .next : .previous)
            guard await wait(3), let s = state else { print("FAIL keine Antwort bei Befehl \(i)"); fails += 1; continue }
            times.append(Int(Date().timeIntervalSince(t) * 1000))
            // Erwartung nur für die Richtung prüfen: Folie oder Aufbauschritt muss sich passend bewegen.
            let moved = (s.slide, s.step) > (expect.slide, expect.step) ? 1 : (s.slide, s.step) < (expect.slide, expect.step) ? -1 : 0
            if moved != (fwd ? 1 : -1) { print("FAIL Befehl \(i) \(fwd ? "next" : "prev"): \(expect) -> \(s.slide)/\(s.step)"); fails += 1 }
            expect = (s.slide, s.step)
            if s.slide == s.count && fwd { break }
        }
        let sorted = times.sorted()
        print("Befehle: \(times.count), Median \(sorted[sorted.count / 2]) ms, Max \(sorted.last!) ms, Fehler: \(fails)")

        send(.goTo(12)); _ = await wait(5)
        print("goTo(12) -> \(state!.slide)/\(state!.count) \(state!.slide == 12 ? "ok" : "FAIL")")
        send(.black(true)); _ = await wait(3); print("black -> \(state!.black)")
        send(.black(false)); _ = await wait(3); print("unblack -> \(state!.black)")
        link.stop()
        exit(fails == 0 ? 0 : 1)
    }
}
