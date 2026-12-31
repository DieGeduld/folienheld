# Folienheld

**Dein Handy steuert PowerPoint, am Mac und unter Windows.** Blättern, Notizen lesen, die nächste Folie sehen, mit dem Finger einen Laserpointer
am Beamer führen. Für Lehrkräfte gibt es dazu einen Sitzplan, in dem man Mitarbeit antippt und am Ende als Tabelle speichert.

Kostenlos, ohne Konto, ohne Cloud: Handy und Rechner sprechen direkt miteinander, verschlüsselt über WLAN oder Bluetooth.

[![Folienheld: Du hast die Folien in der Hand](docs/bilder/vorschau.jpg)](https://folienheld.at)

## Herunterladen

Folienheld besteht aus zwei Apps, einer für den Rechner und einer fürs Handy. Sie arbeiten in jeder Mischung zusammen, also auch iPhone mit Windows
oder Android mit Mac. Noch ist alles eine Testversion.

| Rechner | |
|---|---|
| **Mac** ab macOS 14, nur Apple-Chip | [Folienheld-Mac.dmg](https://github.com/DieGeduld/folienheld/releases/latest/download/Folienheld-Mac.dmg) laden, öffnen, in „Programme“ ziehen |
| **Windows** 10 und 11 | [Folienheld-Windows.zip](https://github.com/DieGeduld/folienheld/releases/latest/download/Folienheld-Windows.zip) laden, auspacken, `Folienheld.exe` starten |

| Handy | |
|---|---|
| **iPhone und iPad** ab iOS 17 | bald im App Store |
| **Android** ab Version 10 | bald bei Google Play |

Neue Versionen holt sich die App am Rechner auf Knopfdruck: „Nach Updates suchen“. Wie es nach dem Laden weitergeht und Antworten auf häufige Fragen
stehen auf [folienheld.at](https://folienheld.at). Etwas klappt nicht? Schreib es unter
[Issues](https://github.com/DieGeduld/folienheld/issues) oder an folienheld.app@gmail.com.

## Was hier liegt

| Ordner | Inhalt |
|---|---|
| `AlleSysteme/` | **Die App**, für alle Systeme in C# mit .NET und Avalonia. Aufbau, Bauen, Prüfen und Veröffentlichen erklärt die [LIESMICH.md](AlleSysteme/LIESMICH.md) dort. |
| `docs/` | Die Webseite folienheld.at. `Scripts/webseite.sh` prüft sie und lädt sie hoch. |
| `iOS/`, `Mac/`, `Shared/` | Die erste App, nur für Mac, iPhone und iPad, in Swift. Siehe unten. |
| `Prototype/` | Testwerkzeuge, Messungen und das App-Symbol: Aus `symbol.svg` macht `make-icon.swift` alle Größen. |

Nach jedem Hochladen baut und prüft GitHub die App für alle Systeme (`.github/workflows/alle-systeme.yml`).

## Die erste App

Mit ihr hat Folienheld angefangen. Weiter geht es mit der neuen App. Die beiden verstehen sich nicht, denn die erste verbindet sich über Apples
Multipeer Connectivity.

- **Bauen:** `Folienheld.xcodeproj` mit Xcode 16 oder neuer öffnen, unter *Signing & Capabilities* das eigene Team wählen, dann die Schemes
  `FolienheldMac` und `Folienheld` starten. Tests: `cd Shared && swift test`.
- **Aufbau:** `Mac/` steuert PowerPoint per AppleScript (`Mac/Sources/ppt.applescript`) und ist die einzige Quelle der Wahrheit: Der Mac schickt
  seinen Stand bei jeder Änderung vollständig ans iPhone. `Shared/` enthält Protokoll, Kopplung, Verbindung und Sitzplan.
- **Kopplung:** Der vierstellige Code gilt einmal. Nach 5 falschen Codes macht der Mac 1 Minute Pause, danach jedes Mal doppelt so lange.
- **Grenzen von PowerPoint am Mac:** `go to slide` geht in der Bildschirmpräsentation nicht, der direkte Sprung tippt deshalb die Foliennummer und
  braucht die Bedienungshilfen. Der Aufbauschritt einer Folie lässt sich nicht auslesen und wird geschätzt. Folienbilder gibt PowerPoint ohne
  Nachfrage nur im eigenen Ordner aus.
- [AppStore.md](AppStore.md) enthält die Texte, die für ihre Veröffentlichung gedacht waren.

## Lizenz

MIT, siehe [LICENSE](LICENSE). Welche Software von anderen in den Apps steckt, steht samt den Lizenztexten in
[Lizenzen.txt](AlleSysteme/Lizenzen.txt) und in jeder App unter „Lizenzen“.

Folienheld ist ein freies, nicht-kommerzielles Projekt und nicht mit Microsoft, Apple oder Google verbunden.
