# Folienheld

Fernbedienung für **PowerPoint am Mac** mit **iPhone oder iPad**: blättern, direkt springen, Notizen und nächste Folie,
Laserpointer am Beamer – und für Lehrkräfte ein Sitzplan, in dem man Mitarbeit antippt und als CSV exportiert.

Alles lokal: Die Geräte verbinden sich direkt über WLAN oder Bluetooth (Multipeer Connectivity, verschlüsselt). Keine Server, kein Konto.

Webseite: https://DieGeduld.github.io/folienheld

## Aufbau

| Ordner | Inhalt |
|---|---|
| `AlleSysteme/` | Zweite App, in Arbeit: eine gemeinsame für iPhone, iPad, Android, Mac und Windows. Alles dazu in der `LIESMICH.md` dort. |
| `Mac/` | Menüleisten-App (macOS 14+). Steuert PowerPoint per AppleScript (`Mac/Sources/ppt.applescript`), exportiert Folienbilder, Laserpointer-Overlay, Klassen und Mitarbeit. |
| `iOS/` | Fernbedienung für iPhone und iPad (iOS 17+). |
| `Shared/` | Swift-Paket `RemoteKit`: Protokoll, Kopplung, Verbindung, Sitzplan – mit Tests. |
| `Prototype/` | Testwerkzeuge: Kommandozeilen-Client, Symbol-Generator, AppleScript-Test. |
| `docs/` | Webseite (GitHub Pages). |

Der Mac ist die einzige Quelle der Wahrheit: Er liest den Stand aus PowerPoint und schickt ihn bei jeder Änderung vollständig ans iPhone.

## Bauen

Xcode 16 oder neuer, `Folienheld.xcodeproj` öffnen, unter *Signing & Capabilities* das eigene Team wählen, dann die Schemes
`FolienheldMac` und `Folienheld` starten.

Tests des gemeinsamen Pakets:

```sh
cd Shared && swift test
```

## Bekannte Grenzen (PowerPoint 16.x)

- `go to slide` funktioniert in der Bildschirmpräsentation nicht; der direkte Sprung tippt die Foliennummer (braucht Bedienungshilfen), sonst wird schrittweise geblättert.
- Der aktuelle Aufbauschritt einer Folie lässt sich nicht auslesen und wird geschätzt.
- PowerPoint ist sandboxed und exportiert ohne Nachfrage nur in den eigenen Container.

## Lizenz

MIT – siehe [LICENSE](LICENSE).
