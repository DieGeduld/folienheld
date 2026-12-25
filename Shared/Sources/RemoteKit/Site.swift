import Foundation

/// Webseite: Quelle der Mac-App, Hilfe und Datenschutzerklärung.
public enum Site {
    public static let home = URL(string: "https://diegeduld.github.io/folienheld/")!
    public static let privacy = home.appending(path: "datenschutz.html")
}
