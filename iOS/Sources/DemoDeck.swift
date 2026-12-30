import SwiftUI

/// Beispiel-Präsentation für die Demo ohne Mac, gezeichnet statt als Bilder mitgeliefert. Die Webseite zeigt dieselben Folien.
@MainActor
enum DemoDeck {
    static let title = "Das Sonnensystem"
    static let size = CGSize(width: 640, height: 360)

    /// Eine Notiz je Folie.
    static let notes = [
        "Fragen: Welche Planeten kennt ihr schon?\nLicht aus, sobald alle sitzen.",
        "Reihum vorlesen lassen und mit dem Laserpointer zeigen: Finger auf die Folie legen und kurz halten.\nPluto gilt seit 2006 als Zwergplanet.",
        "Auf Merkur, Venus, Erde und Mars könnte man stehen, auf den vier Riesen nicht.",
        "Ginge die Sonne plötzlich aus, würden wir es erst nach gut 8 Minuten merken.\nBei Neptun dauert es mehr als 4 Stunden.",
        "Antwort: Jupiter. Sein Großer Roter Fleck ist breiter als die Erde.\nWer sich meldet, bekommt oben unter „Mitarbeit“ einen Tipp auf den Namen.",
        "Alle sprechen den Merksatz gemeinsam.\nHausübung: einen eigenen Merksatz erfinden.",
    ]

    /// Folie als Bild, 1280 × 720 wie vom Mac.
    static func image(_ slide: Int) -> CGImage? {
        let renderer = ImageRenderer(content: DemoSlide(number: slide).frame(width: size.width, height: size.height))
        renderer.scale = 2
        return renderer.cgImage
    }
}

private struct Planet: Identifiable {
    let name: String, size: Double, light: Color, dark: Color
    var id: String { name }

    static let all = [
        Planet(name: "Merkur", size: 16, light: Color(hex: 0xD8C7B6), dark: Color(hex: 0x7D6E63)),
        Planet(name: "Venus", size: 25, light: Color(hex: 0xF7DCA6), dark: Color(hex: 0xB98A4A)),
        Planet(name: "Erde", size: 27, light: Color(hex: 0x6FC3FF), dark: Color(hex: 0x1E5FA8)),
        Planet(name: "Mars", size: 20, light: Color(hex: 0xF79A6B), dark: Color(hex: 0xA4452C)),
        Planet(name: "Jupiter", size: 84, light: Color(hex: 0xF6D9B4), dark: Color(hex: 0xB9855A)),
        Planet(name: "Saturn", size: 62, light: Color(hex: 0xF7E3AC), dark: Color(hex: 0xC29B4B)),
        Planet(name: "Uranus", size: 42, light: Color(hex: 0xB9EEF0), dark: Color(hex: 0x4F9CA8)),
        Planet(name: "Neptun", size: 40, light: Color(hex: 0x7F9CFF), dark: Color(hex: 0x2C3FA0)),
    ]
}

private extension Color {
    init(hex: Int) { self.init(red: Double(hex >> 16 & 255) / 255, green: Double(hex >> 8 & 255) / 255, blue: Double(hex & 255) / 255) }
    static let sun = Color(hex: 0xFFC94D)
}

/// Kugel mit Licht von links oben; Jupiter mit Streifen und Fleck, Saturn mit Ring.
private struct Globe: View {
    let planet: Planet
    var scale = 1.0

    var body: some View {
        let d = planet.size * scale
        ZStack {
            Circle().fill(LinearGradient(colors: [planet.light, planet.dark], startPoint: .topLeading, endPoint: .bottomTrailing))
            if planet.name == "Jupiter" {
                ZStack {
                    ForEach([(-0.27, 0.10), (-0.06, 0.06), (0.13, 0.13), (0.34, 0.07)], id: \.0) { y, h in
                        Rectangle().fill(planet.dark.opacity(0.45)).frame(width: d, height: d * h).offset(y: d * y)
                    }
                    Ellipse().fill(Color(hex: 0xC8553D)).frame(width: d * 0.24, height: d * 0.14).offset(x: d * 0.14, y: d * 0.17)
                }
                .frame(width: d, height: d).clipShape(Circle())
            }
            Circle().fill(RadialGradient(colors: [.clear, .black.opacity(0.5)], center: UnitPoint(x: 0.32, y: 0.3), startRadius: d * 0.25, endRadius: d * 0.8))
            if planet.name == "Saturn" {
                ZStack {   // hinten blass, vorne kräftig
                    Ellipse().trim(from: 0.5, to: 1).stroke(planet.light.opacity(0.3), lineWidth: d * 0.09)
                    Ellipse().trim(from: 0, to: 0.5).stroke(planet.light, lineWidth: d * 0.09)
                }
                .frame(width: d * 1.75, height: d * 0.5).rotationEffect(.degrees(-14))
            }
        }
        .frame(width: d, height: d)
    }
}

private struct DemoSlide: View {
    let number: Int

    var body: some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: [Color(hex: 0x0B1033), Color(hex: 0x251A55)], startPoint: .topLeading, endPoint: .bottomTrailing)
            Canvas { g, size in   // Sterne, immer an denselben Stellen
                for i in 1...90 where i != 63 {   // Stern 63 klebte am Wort „Neptun“
                    let x = (Double(i) * 0.6180339).truncatingRemainder(dividingBy: 1), y = (Double(i * i) * 0.3819).truncatingRemainder(dividingBy: 1)
                    let r = i % 9 == 0 ? 1.1 : 0.6
                    g.fill(Circle().path(in: CGRect(x: x * size.width, y: y * size.height, width: 2 * r, height: 2 * r)), with: .color(.white.opacity(0.35)))
                }
            }
            content
        }
        .foregroundStyle(.white)
        .environment(\.colorScheme, .dark)
    }

    @ViewBuilder private var content: some View {
        switch number {
        case 1: cover
        case 2: row
        case 3: kinds
        case 4: light
        case 5: question
        default: mnemonic
        }
    }

    private func headline(_ title: String, _ sub: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 32, weight: .bold))
            Text(sub).font(.system(size: 15)).foregroundStyle(.white.opacity(0.75))
        }
        .padding(.leading, 36).padding(.top, 30)
    }

    /// Sonne links am Rand, die Planeten abwechselnd oben und unten auf ihren Bahnen.
    private var cover: some View {
        ZStack {
            ForEach(Array(Planet.all.enumerated()), id: \.offset) { i, planet in
                let radius = [190.0, 242, 294, 348, 428, 512, 590, 655][i], y = [-108.0, 112, -106, 118, -100, 112, -98, 108][i]
                Circle().stroke(.white.opacity(0.16), lineWidth: 1).frame(width: 2 * radius, height: 2 * radius).position(x: -40, y: 180)
                Globe(planet: planet, scale: 0.85).position(x: -40 + (radius * radius - y * y).squareRoot(), y: 180 + y)
            }
            Circle().fill(Color.sun.opacity(0.35)).frame(width: 330, height: 330).blur(radius: 26).position(x: -40, y: 180)
            Circle().fill(RadialGradient(colors: [Color(hex: 0xFFE9A8), .sun, Color(hex: 0xFF9A3D)], center: .center, startRadius: 40, endRadius: 140))
                .frame(width: 280, height: 280).position(x: -40, y: 180)
            VStack(alignment: .leading, spacing: 6) {
                Text(DemoDeck.title).font(.system(size: 42, weight: .bold))
                Text("Acht Planeten und ein Stern").font(.system(size: 19)).foregroundStyle(.white.opacity(0.8))
            }
            .position(x: 385, y: 182)
        }
    }

    private var row: some View {
        ZStack(alignment: .topLeading) {
            headline("Die acht Planeten", "Von der Sonne aus gezählt, Größen nicht maßstabsgetreu")
            HStack(spacing: 0) {
                ForEach(Planet.all) { planet in
                    VStack(spacing: 10) {
                        Globe(planet: planet, scale: 0.92).frame(height: 96)
                        Text(planet.name).font(.system(size: 13, weight: .medium)).fixedSize()
                    }
                    .frame(width: planet.name == "Saturn" ? 116 : planet.name == "Jupiter" ? 92 : 62)
                }
            }
            .frame(width: 640).position(x: 320, y: 225)
        }
    }

    private var kinds: some View {
        ZStack(alignment: .topLeading) {
            headline("Gestein oder Gas?", "Zwei Arten von Planeten")
            HStack(spacing: 20) {
                kind("Gesteinsplaneten", "Klein, mit festem Boden", Array(Planet.all.prefix(4)), 1.3)
                kind("Gas- und Eisriesen", "Groß, ohne festen Boden", Array(Planet.all.suffix(4)), 0.55)
            }
            .padding(.horizontal, 36).padding(.top, 118)
        }
    }

    private func kind(_ title: String, _ text: String, _ planets: [Planet], _ scale: Double) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 19, weight: .semibold))
            Text(text).font(.system(size: 14)).foregroundStyle(.white.opacity(0.75))
            HStack(spacing: 0) {
                ForEach(planets) { planet in
                    VStack(spacing: 8) {
                        Globe(planet: planet, scale: scale).frame(height: 58)
                        Text(planet.name).font(.system(size: 12, weight: .medium)).fixedSize()
                    }
                    .frame(maxWidth: .infinity)
                }
            }
            .frame(maxHeight: .infinity)
        }
        .padding(18).frame(height: 208)
        .background(.white.opacity(0.09), in: RoundedRectangle(cornerRadius: 14))
    }

    /// Laufzeit des Sonnenlichts in Minuten, gerundet.
    private var light: some View {
        ZStack(alignment: .topLeading) {
            headline("Wie lange ist das Licht unterwegs?", "Von der Sonne bis zum Planeten")
            VStack(alignment: .leading, spacing: 11) {
                ForEach([("Erde", 8.3, "8 Minuten"), ("Mars", 12.7, "13 Minuten"), ("Jupiter", 43, "43 Minuten"),
                         ("Saturn", 80, "1 Stunde 20"), ("Uranus", 160, "2 Stunden 40"), ("Neptun", 250, "4 Stunden 10")], id: \.0) { name, minutes, text in
                    HStack(spacing: 10) {
                        Text(name).font(.system(size: 16, weight: .medium)).frame(width: 64, alignment: .trailing)
                        Capsule().fill(LinearGradient(colors: [Color(hex: 0xFF9A3D), .sun], startPoint: .leading, endPoint: .trailing))
                            .frame(width: max(14, minutes * 1.45), height: 14)
                        Text(text).font(.system(size: 14)).foregroundStyle(.white.opacity(0.85))
                    }
                }
            }
            .padding(.leading, 36).padding(.top, 124)
        }
    }

    private var question: some View {
        ZStack(alignment: .topLeading) {
            Globe(planet: Planet.all[4], scale: 4.6).position(x: 560, y: 225)
            VStack(alignment: .leading, spacing: 14) {
                Text("Frage an euch").font(.system(size: 18, weight: .semibold)).foregroundStyle(Color.sun)
                Text("Auf welchem\nPlaneten tobt ein\nSturm, der größer ist\nals die Erde?").font(.system(size: 33, weight: .bold)).lineSpacing(2)
            }
            .padding(.leading, 36).padding(.top, 66)
        }
    }

    private var mnemonic: some View {
        ZStack(alignment: .topLeading) {
            headline("So merkst du dir die Reihenfolge", "Jeder Anfangsbuchstabe steht für einen Planeten")
            HStack(alignment: .top, spacing: 0) {
                ForEach(Array(zip(["Mein", "Vater", "erklärt", "mir", "jeden", "Sonntag", "unseren", "Nachthimmel"], Planet.all)), id: \.0) { word, planet in
                    VStack(spacing: 12) {
                        (Text(word.prefix(1)).foregroundStyle(Color.sun) + Text(word.dropFirst())).font(.system(size: 14, weight: .bold)).fixedSize()
                        Globe(planet: planet, scale: 0.5).frame(height: 46)
                        Text(planet.name).font(.system(size: 12)).foregroundStyle(.white.opacity(0.8)).fixedSize()
                    }
                    .frame(width: word == "Nachthimmel" ? 100 : 72)
                }
            }
            .frame(width: 640).position(x: 320, y: 228)
        }
    }
}
