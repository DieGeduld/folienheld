# App Store: Angaben für Version 1.0

Texte zum Einfügen in App Store Connect. Die Längen sind gegen Apples Grenzen gezählt.

## Reihenfolge

1. **Apple Developer Program** abschließen (99 USD im Jahr). Als Anbieter steht im App Store der Name, mit dem du dich anmeldest.
2. In Xcode bei beiden Apps das bezahlte Team wählen. Ist `at.folienheld.app` noch an das kostenlose Team gebunden, eine neue Bundle-ID nehmen.
3. Vor der Prüfung ausprobieren, in dieser Reihenfolge: beide neuen Apps auf deinen eigenen Geräten (auch den Laserpointer am echten iPhone und iPad, er ist neu gebaut), die Verbindung im Schul-WLAN und einmal ganz ohne gemeinsames WLAN, zuletzt die Mac-App auf einem fremden Mac.
4. **Mac-App**: `Scripts/release-mac.sh` baut sie und lässt sie von Apple auf Schadsoftware prüfen. Die ZIP-Datei als Version `v1.0` unter GitHub Releases hochladen.
5. **Webseite** veröffentlichen: den Inhalt von `docs/` nach `folienheld.at` laden, vorher in `docs/datenschutz.html` bei `SERVER` die Speicherdauer eintragen. Die alte Adresse bei GitHub leitet danach dorthin weiter. In `docs/index.html` den Link zum Release eintragen: ganz unten bei `MACAPP` und in der Frage „Warum kommt die Mac-App nicht aus dem App Store?“. An beiden Stellen steht bis dahin „zum Start“. Support- und Datenschutz-Adresse müssen vor der Prüfung erreichbar sein.
6. iPhone-App in Xcode archivieren und hochladen (*Product → Archive*), Angaben von unten eintragen, einreichen. Freigabe auf „manuell“ stellen.
7. Nach der Zusage: App freigeben und bei `APPSTORE` in `docs/index.html` den Link zum App Store eintragen (drei Stellen: Kopf der Datei, erste Folie, Schluss).

## Texte

**Name** (höchstens 30 Zeichen)

```text
Folienheld – Fernbedienung
```

**Untertitel** (höchstens 30 Zeichen)

```text
Folien steuern im Unterricht
```

**Werbetext** (höchstens 170 Zeichen)

```text
Dein iPhone steuert PowerPoint am Mac: Notizen, nächste Folie, Laserpointer und Mitarbeit im Sitzplan. Mit eingebauter Demo zum Ausprobieren ohne Mac.
```

**Schlagwörter** (höchstens 100 Byte, Umlaute zählen doppelt)

```text
präsentation,laserpointer,beamer,lehrer,schule,mitarbeit,sitzplan,notizen,vortrag,klasse,remote
```

„PowerPoint“ steht mit Absicht nur im Werbetext und in der Beschreibung: Apple erlaubt fremde Marken nicht in Name, Untertitel und Schlagwörtern (Richtlinie 2.3.7).

**Beschreibung** (höchstens 4000 Zeichen)

```text
Folienheld macht dein iPhone oder iPad zur Fernbedienung für PowerPoint am Mac. Gemacht für den Unterricht, gut für jeden Vortrag.

IN DEINER HAND
• Aktuelle Folie, nächste Folie, Notizen und Zeit auf einen Blick
• Zwei große Tasten zum Blättern
• Folienübersicht, um an jede Stelle zu springen
• Laserpointer: Finger auf die Folie legen, der rote Punkt erscheint auf der Leinwand
• Leinwand schwarz schalten, wenn alle zu dir schauen sollen

MITARBEIT FESTHALTEN
• Der Sitzplan deiner Klasse liegt gleich neben den Folien
• Ein Tipp auf den Namen zählt eine Meldung, doppelt tippen nimmt sie zurück
• Am Mac speicherst du die Mitarbeit als Tabelle für Excel

PRIVAT
• iPhone und Mac sprechen direkt und verschlüsselt miteinander
• Kein Konto, keine Server, keine Werbung
• Klassen und Mitarbeit speichert nur dein Mac

DAS BRAUCHST DU
• Einen Mac mit macOS 14 oder neuer und Microsoft PowerPoint
• Die Mac-App Folienheld: folienheld.at
• Eingeschaltetes WLAN an beiden Geräten

Ohne Mac zeigt dir die eingebaute Demo alles mit einer Beispiel-Präsentation und einem Beispiel-Sitzplan.

Folienheld ist ein nicht-kommerzielles Projekt mit offenem Quellcode und nicht mit Microsoft oder Apple verbunden. PowerPoint ist eine Marke der Microsoft Corporation.
```

**Hinweise für die Prüfung** (höchstens 4000 Byte, Englisch)

```text
Folienheld is a remote control for Microsoft PowerPoint on a Mac, made for teachers.

REVIEW WITHOUT A MAC
No account and no second device are needed. On the first screen tap "Ohne Mac ausprobieren" (try without a Mac). A sample presentation with 6 slides and a class with invented names opens. All features work as they do with a real Mac:
1. "Präsentation starten" starts the presentation.
2. The two blue arrow buttons go to the previous and next slide.
3. Touch and hold the slide, then drag: laser pointer.
4. The "..." button opens the slide overview ("Folienübersicht") and the black screen ("Bildschirm schwarz").
5. "Mitarbeit" shows the seating plan. Tap a name to count participation, double-tap to undo.
"Beenden" leaves the demo.

REVIEW WITH A MAC
The Mac app is available at https://folienheld.at/ and is notarized by Apple. It is not in the Mac App Store because it controls PowerPoint with AppleScript and keystrokes. The four-digit pairing code is shown when you click the Folienheld icon in the menu bar.
The iPhone and the Mac connect directly (Multipeer Connectivity). This is why the app asks for access to the local network.

PRIVACY
No data leaves the user's own devices. Class lists and participation are stored on the user's Mac only.
```

## Weitere Angaben

| Feld | Eintrag |
|---|---|
| Sprache | Deutsch |
| Kategorie | Bildung, zweite Kategorie Produktivität |
| Preis | kostenlos |
| Support-URL | https://folienheld.at/#fragen |
| Marketing-URL | https://folienheld.at/ |
| Datenschutz-URL | https://folienheld.at/datenschutz.html |
| Copyright | 2026 Timo Fabian Wolf |
| App-Datenschutz | „Daten werden nicht erfasst“. Alles bleibt auf den eigenen Geräten. |
| Altersfreigabe | Fragebogen ausfüllen, alle Fragen treffen nicht zu. |
| Verschlüsselung | Nur die in iOS eingebaute. Dafür verlangt Apple keine Unterlagen. In `iOS/Info.plist` steht es schon, die Frage beim Hochladen entfällt. |
| Händlerstatus (EU) | Musst du selbst einschätzen. Apple schreibt, wer ohne kommerzielle Absicht entwickelt, gelte unter Umständen nicht als Händler. Bei Händlern stehen Adresse, Telefon und E-Mail öffentlich im App Store. |

## Bilder

Liegen fertig in `build/app-store/` (nicht im Repository), je fünf Stück, in dieser Reihenfolge hochladen:

| Ordner | Größe | Feld in App Store Connect |
|---|---|---|
| `iPhone groß` | 1320 × 2868 | iPhone with Dynamic Island (large display) |
| `iPhone mittel` | 1206 × 2622 | iPhone with Dynamic Island (medium display) |
| `iPad` | 2752 × 2064 | iPad 13" |

Apples Vorgaben widersprechen sich, welche der beiden iPhone-Größen Pflicht ist, deshalb beide hochladen. Die Bilder stammen aus der App im Simulator, Klasse und Präsentation sind erfunden. Für das iPhone Duo verlangt Apple eigene Bilder erst ab April 2027 und nur, wenn die App mit dem SDK von iOS 27.1 oder neuer gebaut ist.
