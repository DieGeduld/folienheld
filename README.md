# Folienheld

Fernbedienung für **PowerPoint am Mac** mit **iPhone oder iPad**: blättern, direkt springen, Notizen und nächste Folie,
Laserpointer am Beamer – und für Lehrkräfte ein Sitzplan, in dem man Mitarbeit antippt und als CSV exportiert.

Alles lokal: Die Geräte verbinden sich direkt über WLAN (Multipeer Connectivity, verschlüsselt). Keine Server, kein Konto.

Webseite: https://folienheld.at

## Aufbau

| Ordner | Inhalt |
|---|---|
| `AlleSysteme/` | Zweite App, in Arbeit: eine gemeinsame für iPhone, iPad, Android, Mac und Windows. Alles dazu in der `LIESMICH.md` dort. |
| `Mac/` | Menüleisten-App (macOS 14+). Steuert PowerPoint per AppleScript (`Mac/Sources/ppt.applescript`), exportiert Folienbilder, Laserpointer-Overlay, Klassen und Mitarbeit. |
| `iOS/` | Fernbedienung für iPhone und iPad (iOS 17+). „Ohne Mac ausprobieren“ startet eine Demo mit Beispiel-Folien (`DemoDeck.swift`). |
| `Shared/` | Swift-Paket `RemoteKit`: Protokoll, Kopplung, Verbindung, Sitzplan, nachgespielter Mac für die Demo – mit Tests. |
| `Prototype/` | Testwerkzeuge: Kommandozeilen-Client, Symbol-Generator, AppleScript-Test. |
| `docs/` | Webseite (folienheld.at, liegt bei Host Europe). |
| `AppStore.md` | Texte, Angaben und Reihenfolge für die Veröffentlichung im App Store. |

Der Mac ist die einzige Quelle der Wahrheit: Er liest den Stand aus PowerPoint und schickt ihn bei jeder Änderung vollständig ans iPhone.

## Bauen

Xcode 16 oder neuer, `Folienheld.xcodeproj` öffnen, unter *Signing & Capabilities* das eigene Team wählen, dann die Schemes
`FolienheldMac` und `Folienheld` starten.

Tests des gemeinsamen Pakets:

```sh
cd Shared && swift test
```

## Kopplung und Versionen

- Der vierstellige Code gilt einmal. Nach 5 falschen Codes macht der Mac 1 Minute Pause, danach jedes Mal doppelt so lange (`CodeLock`). Gekoppelte Geräte verbinden sich trotzdem.
- Beide Apps nennen ihre Protokollversion (`Wire.version`). Sie steigt nur, wenn alte Apps mit neuen Nachrichten nicht mehr zurechtkämen. Dann zeigen beide Seiten, welche App zu alt ist.

## Bekannte Grenzen (PowerPoint 16.x)

- `go to slide` funktioniert in der Bildschirmpräsentation nicht; der direkte Sprung tippt die Foliennummer (braucht Bedienungshilfen), sonst wird schrittweise geblättert.
- Der aktuelle Aufbauschritt einer Folie lässt sich nicht auslesen und wird geschätzt.
- PowerPoint ist sandboxed und exportiert ohne Nachfrage nur in den eigenen Container.

## Lizenz

MIT – siehe [LICENSE](LICENSE).
