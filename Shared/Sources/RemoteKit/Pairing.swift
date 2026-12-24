import Foundation

/// Kommt als Einladungs-Kontext mit jeder Verbindungsanfrage des iPhones.
/// Erste Verbindung: `code` = vierstelliger Code aus der Mac-Menüleiste. Danach reicht der `token`.
/// ponytail: Der Kontext reist vor der Verschlüsselung der Sitzung; gegen Mitschüler genügt das, gegen
/// gezieltes Mitschneiden nicht (dann: Zertifikate als securityIdentity).
public struct Hello: Codable, Sendable, Equatable {
    public var token: String
    public var code: String?
    public init(token: String, code: String? = nil) { self.token = token; self.code = code }
}

public enum Pairing {
    public enum Decision: Equatable { case accept, acceptAndLearn(String), reject(wrongCode: Bool) }

    /// Darf dieses Gerät steuern? Nur ein Steuergerät gleichzeitig; dasselbe Gerät darf sich neu verbinden.
    /// `connected`: Token des Geräts, das gerade steuert. Der Name taugt dafür nicht, iOS nennt jedes iPhone „iPhone“.
    /// `requireCode: false` = jedes Gerät darf ohne Code (bequem zu Hause, unsicher im Klassenraum).
    public static func decide(_ hello: Hello?, code: String, known: Set<String>, connected: String?, requireCode: Bool = true) -> Decision {
        guard let hello, !hello.token.isEmpty else { return .reject(wrongCode: false) }
        if let connected, connected != hello.token { return .reject(wrongCode: false) }
        if known.contains(hello.token) || !requireCode { return .accept }
        if let c = hello.code { return c == code ? .acceptAndLearn(hello.token) : .reject(wrongCode: true) }
        return .reject(wrongCode: false)
    }

    public static func newCode() -> String { String(format: "%04d", Int.random(in: 0...9999)) }
}
