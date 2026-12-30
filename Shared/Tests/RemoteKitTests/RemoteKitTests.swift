import Testing
import Foundation
import CoreGraphics
@testable import RemoteKit

// Folien 1–6, Folie 3 ausgeblendet, Folie 4 mit 2 Aufbauschritten.
let deck = Deck(parsing: "1 false 0\n2 false 0\n3 true 0\n4 false 2\n5 false 0\n6 false 0\n")

@Test func sichtbareNummern() {
    #expect(deck.visibleCount == 5)
    #expect(deck.visible(2) == 2)
    #expect(deck.visible(3) == 2)   // ausgeblendet → letzte sichtbare davor
    #expect(deck.visible(4) == 3)
    #expect(deck.physical(3) == 4)
    #expect(deck.physical(5) == 6)
    #expect(deck.physical(6) == nil)
}

@Test func aufbauschritte() {
    #expect(deck.step(from: (2, 0), to: 4, command: .next) == 0)        // vorwärts auf neue Folie
    #expect(deck.step(from: (4, 0), to: 4, command: .next) == 1)
    #expect(deck.step(from: (4, 2), to: 4, command: .next) == 2)        // nicht über das Maximum
    #expect(deck.step(from: (5, 0), to: 4, command: .previous) == 2)    // rückwärts: Endzustand
    #expect(deck.step(from: (4, 1), to: 4, command: .previous) == 0)
    #expect(deck.step(from: (4, 1), to: 4, command: nil) == 1)          // Polling ohne Wechsel
}

@Test func protokoll() {
    let s = ShowState(phase: .showing, title: "Ä", slide: 7, count: 24, step: 1, steps: 3)
    #expect(Wire.decode(HostMessage.self, Wire.encode(HostMessage.state(s))) == .state(s))
    #expect(Wire.decode(Command.self, Wire.encode(Command.goTo(12))) == .goTo(12))
    let img = HostMessage.image(deck: "d", slide: 3, jpeg: Data([0xFF, 0xD8, 0x00]))
    #expect(Wire.decode(HostMessage.self, Wire.encode(img)) == img)
    let d = HostMessage.deck(DeckInfo(id: "d", count: 2, aspect: 16.0 / 9, notes: ["Ä\nzwei", ""]))
    #expect(Wire.decode(HostMessage.self, Wire.encode(d)) == d)
}

@Test func notizen() {
    let raw = "### 1\nErster Absatz\rZweiter\u{0B}Zeile\n### 2\n\n### 3\nÄ – ü\n### 4\nvier\r\n### 5\n\n### 6\nsechs\n"
    let all = Deck.parseNotes(raw)
    #expect(all == ["Erster Absatz\nZweiter\nZeile", "", "Ä – ü", "vier", "", "sechs"])
    #expect(deck.visibleNotes(all) == ["Erster Absatz\nZweiter\nZeile", "", "vier", "", "sechs"])   // Folie 3 ausgeblendet
}

@Test func letterbox() {
    let beamer43 = CGRect(x: 0, y: 0, width: 1024, height: 768)
    // 16:9-Folie auf 4:3-Beamer: Ränder oben und unten (je 96 px)
    #expect(Letterbox.slideRect(aspect: 16.0 / 9, in: beamer43) == CGRect(x: 0, y: 96, width: 1024, height: 576))
    #expect(Letterbox.point(x: 0, y: 0, aspect: 16.0 / 9, in: beamer43) == CGPoint(x: 0, y: 96))
    #expect(Letterbox.point(x: 0.5, y: 1, aspect: 16.0 / 9, in: beamer43) == CGPoint(x: 512, y: 672))
    // 4:3-Folie auf 16:9-Beamer: Ränder links und rechts
    let beamer169 = CGRect(x: 1728, y: 0, width: 1920, height: 1080)
    #expect(Letterbox.slideRect(aspect: 4.0 / 3, in: beamer169) == CGRect(x: 1728 + 240, y: 0, width: 1440, height: 1080))
    // Passend: keine Ränder; Werte außerhalb 0…1 werden begrenzt
    #expect(Letterbox.point(x: 1.2, y: -0.1, aspect: 16.0 / 9, in: beamer169) == CGPoint(x: 3648, y: 0))
}

@Test func kopplung() {
    let known: Set<String> = ["T1"]
    #expect(Pairing.decide(Hello(token: "T1"), code: "1234", known: known, connected: nil) == .accept)
    #expect(Pairing.decide(Hello(token: "T2", code: "1234"), code: "1234", known: known, connected: nil) == .acceptAndLearn("T2"))
    #expect(Pairing.decide(Hello(token: "T2", code: "9999"), code: "1234", known: known, connected: nil) == .reject(wrongCode: true))
    #expect(Pairing.decide(Hello(token: "T2"), code: "1234", known: known, connected: nil) == .reject(wrongCode: false))
    #expect(Pairing.decide(nil, code: "1234", known: known, connected: nil) == .reject(wrongCode: false))
    // Nur ein Steuergerät: anderes Gerät wird abgewiesen, selbst mit gültigem Token; dasselbe darf neu verbinden.
    #expect(Pairing.decide(Hello(token: "T1"), code: "1234", known: known, connected: "T2") == .reject(wrongCode: false))
    #expect(Pairing.decide(Hello(token: "T1"), code: "1234", known: known, connected: "T1") == .accept)
    #expect(Pairing.newCode().count == 4)
    // Code abgeschaltet: unbekanntes Gerät darf, aber weiterhin nur eines gleichzeitig
    #expect(Pairing.decide(Hello(token: "T9"), code: "1234", known: known, connected: nil, requireCode: false) == .accept)
    #expect(Pairing.decide(Hello(token: "T9"), code: "1234", known: known, connected: "T1", requireCode: false) == .reject(wrongCode: false))
}

@Test func codeSperre() {
    var lock = CodeLock()
    let t = Date(timeIntervalSince1970: 0)
    #expect((1...4).allSatisfy { _ in !lock.wrongCode(at: t) } && !lock.isLocked(at: t))
    #expect(lock.wrongCode(at: t) && lock.isLocked(at: t))              // der 5. sperrt für 1 Minute
    #expect(!lock.wrongCode(at: t + 59) && lock.isLocked(at: t + 59))   // Versuche in der Pause zählen nicht
    #expect(!lock.isLocked(at: t + 60))
    #expect((1...4).allSatisfy { _ in !lock.wrongCode(at: t + 60) })    // danach wieder 5 Versuche …
    #expect(lock.wrongCode(at: t + 60) && lock.isLocked(at: t + 179) && !lock.isLocked(at: t + 180))   // … und doppelt so lange Pause
    var now = t + 180
    for _ in 1...20 {
        while !lock.wrongCode(at: now) {}
        #expect(lock.until.timeIntervalSince(now) <= 3600)
        now = lock.until
    }
    // In der Pause gilt kein Code, auch kein leerer. Gekoppelte Geräte kommen durch.
    #expect(Pairing.decide(Hello(token: "T2", code: "1234"), code: nil, known: ["T1"], connected: nil) == .reject(wrongCode: true))
    #expect(Pairing.decide(Hello(token: "T2", code: ""), code: nil, known: ["T1"], connected: nil) == .reject(wrongCode: true))
    #expect(Pairing.decide(Hello(token: "T1"), code: nil, known: ["T1"], connected: nil) == .accept)
}

@Test func versionen() {
    // Nachrichten von Apps vor 1.0 haben keine Version und müssen lesbar bleiben.
    struct OldHello: Codable { var token = "T1"; var code: String? = "1234" }
    struct OldState: Codable { var phase = "showing", title = "Ä", slide = 2, count = 3, step = 0, steps = 0, black = false, preparing = false, open = ["Ä"] }
    let hello = Wire.decode(Hello.self, Wire.encode(OldHello())), state = Wire.decode(ShowState.self, Wire.encode(OldState()))
    #expect(hello?.token == "T1" && hello?.code == "1234" && hello?.version == nil)
    #expect(state?.slide == 2 && state?.version == nil)
    // Und umgekehrt: Apps von vor 1.0 lesen die neuen.
    #expect(Wire.decode(OldHello.self, Wire.encode(Hello(token: "T3")))?.token == "T3")
    #expect(Wire.decode(OldState.self, Wire.encode(ShowState(phase: .editing, title: "B")))?.title == "B")
    #expect(Wire.decode(Hello.self, Wire.encode(Hello(token: "T1")))?.version == Wire.version)

    #expect(Wire.outdated(other: Wire.version) == nil && Wire.outdated(other: nil) == nil)
    #expect(Wire.outdated(other: Wire.version + 1) == .thisApp && Wire.outdated(other: Wire.version - 1) == .otherApp)
}

@Test func demoOhneMac() {
    var mac = DemoMac(title: "Demo", slides: 3)
    func slide(_ cmd: Command) -> Int { mac.handle(cmd); return mac.state.slide }
    #expect(slide(.next) == 0)                                      // vor dem Start tut Blättern nichts
    #expect(slide(.startShow) == 1 && mac.state.phase == .showing)
    #expect(slide(.previous) == 1 && slide(.next) == 2 && slide(.next) == 3 && slide(.next) == 3)
    #expect(slide(.goTo(2)) == 2 && slide(.goTo(9)) == 2 && slide(.goTo(0)) == 2)
    mac.handle(.black(true)); #expect(mac.state.black)
    #expect(slide(.endShow) == 0 && mac.state.phase == .editing && !mac.state.black)

    mac.handle(.mark(plan: "demo", student: "Anna", delta: 1)); #expect(mac.today["demo"]?["Anna"] == 1)
    mac.handle(.mark(plan: "demo", student: "Anna", delta: -1)); mac.handle(.mark(plan: "demo", student: "Anna", delta: -1))
    #expect(mac.today["demo"]?["Anna"] == nil)
    mac.handle(.mark(plan: "demo", student: "", delta: 1)); #expect(mac.today["demo"]?[""] == nil)   // leerer Platz
    #expect(mac.plan.seats.count == mac.plan.rows * mac.plan.cols && Set(mac.plan.students).count == mac.plan.students.count)
}

@Test func sitzplan() {
    // Excel-CSV mit Strichpunkt, leeren Plätzen und leerer Zeile am Ende
    var p = SeatingPlan(name: "3A", csv: "\u{FEFF}Anna;;Ben\r\n;Cem;\r\n;;\r\n")
    #expect(p.rows == 2 && p.cols == 3)
    #expect(p.seat(0, 0) == "Anna" && p.seat(0, 1) == "" && p.seat(1, 1) == "Cem")
    #expect(p.students == ["Anna", "Ben", "Cem"])
    p.resize(rows: 3, cols: 2)
    #expect(p.seat(0, 0) == "Anna" && p.seat(1, 1) == "Cem" && p.students.count == 2)

    #expect([0, 1, 2, 3, 7].map(Participation.symbol) == ["", "~", "+", "++", "++"])
    let csv = Participation.csv(plan: p, log: ["2026-11-27": ["Anna": 3, "Cem": 1], "2026-11-20": ["Ben": 2]])
    #expect(csv == "\u{FEFF}Name;2026-11-20;2026-11-27\r\nAnna;;++\r\nCem;;~\r\nBen;+;\r\n")
}
