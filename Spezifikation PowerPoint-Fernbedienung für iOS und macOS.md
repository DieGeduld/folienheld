# Spezifikation: PowerPoint-Fernbedienung für iOS und macOS

## 1. Ziel und Umfang

Eine kostenlose, native Lösung, mit der eine laufende PowerPoint-Präsentation auf dem Mac vom iPhone oder iPad aus gesteuert wird. Die Lösung zeigt Vortragsnotizen, die aktuelle und die nächste Folie und bietet einen Laserpointer, der per Finger auf dem Mobilgerät gesteuert und am Beamer angezeigt wird.

**Version 1 umfasst:**

- macOS-Begleit-App (Menüleisten-App) für PowerPoint für Mac
- iOS-/iPadOS-App (Universal-App, iPhone und iPad)
- Verbindung über WLAN und Bluetooth

**Nicht enthalten (später):** Windows, Keynote, Google Slides, Android, Web-Client.

## 2. Systemarchitektur

- **macOS-App (Host):** steuert PowerPoint, liest Folien und Notizen aus, exportiert Folienbilder, zeichnet den Laserpointer am Beamer.
- **iOS-App (Client):** Anzeige- und Steueroberfläche.
- **Transport:** Apple Multipeer Connectivity. Wählt automatisch zwischen Infrastruktur-WLAN, Peer-to-Peer-WLAN (ohne Router) und Bluetooth. Damit werden gesperrte Ports und IP-Adressen im Schulnetz umgangen.
- **Sprache und Frameworks:** Swift, SwiftUI auf beiden Plattformen, gemeinsames Swift Package für Protokoll und Datenmodelle.

## 3. macOS-App: Funktionen

### 3.1 PowerPoint-Steuerung

- Ansteuerung über AppleScript bzw. Apple Events (ScriptingBridge oder NSAppleScript)
- Befehle: Präsentation starten, beenden, nächste Folie, vorige Folie, zu Folie X springen
- Abfrage: aktuelle Foliennummer, Gesamtzahl der Folien, Status (Bearbeitung oder Bildschirmpräsentation)
- Erkennung von Folienwechseln, die direkt am Mac passieren (Polling alle ca. 300 ms oder Ereignis-Abfrage), damit das iPhone synchron bleibt
- Animationen: „Weiter“ löst den nächsten Animationsschritt aus, nicht zwingend die nächste Folie

### 3.2 Inhalte auslesen

- Vortragsnotizen jeder Folie als Text
- Export aller Folien als Bilder (PNG oder JPEG) beim Start bzw. beim Öffnen einer Präsentation
- Zwischenspeicher, damit bei erneuter Verbindung nicht alles neu exportiert werden muss
- Erkennung, wenn die Präsentation geändert wurde, dann Neu-Export

### 3.3 Laserpointer-Overlay

- Randloses, transparentes Fenster über der Bildschirmpräsentation auf dem Beamer-Bildschirm
- Fenster lässt Mausklicks durch (ignoresMouseEvents) und liegt über allen anderen Fenstern
- Roter, leicht leuchtender Punkt, optional mit kurzer Nachzieh-Spur
- Positionsberechnung: Koordinaten vom iPhone kommen normiert (0 bis 1) an und werden auf den Folienbereich umgerechnet, unter Berücksichtigung von schwarzen Rändern bei abweichendem Seitenverhältnis (16:9 oder 4:3)
- Punkt verschwindet sofort, wenn der Finger losgelassen wird

### 3.4 Oberfläche und Systemanforderungen

- Menüleisten-Symbol mit Verbindungsstatus, Name des verbundenen Geräts und Kopplungscode
- Einmalige Freigabe der Automatisierungsrechte (Steuerung von PowerPoint) und gegebenenfalls Bildschirmaufnahme bzw. Bedienungshilfen
- Optional: Autostart beim Anmelden

## 4. iOS-/iPadOS-App: Funktionen

### 4.1 Hauptansicht (Präsentationsmodus)

- Oben: aktuelle Folie, groß
- Daneben (iPad, Querformat) oder klein darunter (iPhone): nächste Folie
- Unten: Vortragsnotizen, scrollbar, einstellbare Schriftgröße
- Große Tasten für vorige und nächste Folie
- Foliennummer, zum Beispiel „7 / 24“, und ein Vortrags-Timer
- Bildschirm bleibt während der Präsentation an (Display-Sperre aus)

### 4.2 Laserpointer

- Finger auf die aktuelle Folie legen und halten: Laserpointer aktiv
- Bewegung des Fingers wird live übertragen (ca. 30 bis 60 Updates pro Sekunde, gedrosselt bei Bluetooth)
- Loslassen: Laserpointer aus
- Kurzes haptisches Feedback beim Aktivieren
- Ein normales Wischen auf der Folie soll nicht versehentlich blättern

### 4.3 Weitere Steuerung

- Optional: Blättern über die Lautstärketasten
- Folienübersicht zum direkten Springen
- Taste für „Bildschirm schwarz“

## 5. Verbindung und Kopplung

- Mac-App macht sich über Multipeer Connectivity sichtbar
- iOS-App listet gefundene Macs auf
- Erstverbindung mit vierstelligem Code, der in der Mac-Menüleiste angezeigt wird
- Danach automatische Wiederverbindung mit bekannten Geräten
- Verschlüsselung über die eingebaute Verschlüsselung von Multipeer Connectivity (encryptionPreference .required)
- Bei Verbindungsabbruch: automatischer Neuversuch, Folienstatus wird danach neu abgeglichen

## 6. Kommunikationsprotokoll

Nachrichten als kompaktes JSON oder binär codiert (Codable).

**Vom iPhone an den Mac:**

- next, previous, goTo(index)
- startShow, endShow, blackScreen
- pointerDown(x, y), pointerMove(x, y), pointerUp

**Vom Mac an das iPhone:**

- presentationInfo(Titel, Anzahl Folien, Seitenverhältnis)
- slideImage(index, Bilddaten), einmalig beim Verbinden
- notes(index, Text)
- slideChanged(index)
- status(Bildschirmpräsentation läuft ja oder nein)

**Bandbreite:** Folienbilder werden einmalig und komprimiert übertragen (zum Beispiel JPEG, ca. 1280 Pixel breit). Danach laufen nur noch kleine Befehle und Koordinaten, das funktioniert auch über Bluetooth flüssig.

## 7. Risiken und offene Punkte

- Umfang der AppleScript-Schnittstelle von PowerPoint für Mac prüfen (Export, Notizen, Animationsschritte)
- Overlay-Fenster über der PowerPoint-Vollbildpräsentation: Verhalten bei Vollbild-Spaces testen
- Verzögerung des Laserpointers über Bluetooth messen
- Verhalten bei mehreren Bildschirmen (Referentenansicht am Laptop, Präsentation am Beamer)
- Datenschutz: alles bleibt lokal, keine Cloud

## 8. Meilensteine

1. **Prototyp Mac:** PowerPoint per AppleScript blättern, Notizen und Folienbilder auslesen
2. **Verbindung:** Multipeer Connectivity zwischen Mac und iPhone, einfache Befehle senden
3. **iOS-Oberfläche:** aktuelle und nächste Folie, Notizen, Tasten
4. **Laserpointer:** Overlay-Fenster und Live-Koordinaten
5. **Feinschliff:** Kopplung, Wiederverbindung, iPad-Layout, Tests im Klassenraum

## 9. Recherche-Stand

### 9.1 PowerPoint per AppleScript

- Grundsätzlich steuerbar: Einstellungen für Bildschirmpräsentation und Übergänge sind per AppleScript erreichbar ([MacTech](http://preserve.mactech.com/articles/mactech/Vol.23/23.03/23.03AppleScriptPowerPoint/index.html)).
- Vorlage: Das Open-Source-Projekt [slideshow von Ralf Engelschall](https://github.com/rse/slideshow/blob/master/connector-osx-ppt2011.scpt) beobachtet und steuert PowerPoint unter macOS per AppleScript. Als Referenz für Blättern und Statusabfrage nutzen.
- Einschränkung Blättern: Zuverlässig nur in der laufenden Bildschirmpräsentation. In der Bearbeitungsansicht funktioniert „go to next slide“ teils nicht ([MacScripter](https://www.macscripter.net/t/applescript-to-move-to-next-slide-in-normal-view-in-powerpoint/70815)). Folge: Die App steuert nur im Präsentationsmodus.
- Einschränkung Notizen: Das Auslesen ist teils schwierig; Nutzer weichen auf simulierte Tastendrücke aus ([MacScripter](https://www.macscripter.net/t/powerpoint-accessing-presenters-notes/76921)). Muss im ersten Prototyp geklärt werden.
- Ausweichlösung Folienbilder: PDF-Export der Präsentation, die Mac-App zerlegt das PDF mit PDFKit in Einzelbilder.

### 9.2 Offene Punkte zur Verbindung

- **Erlaubnis lokales Netzwerk:** iOS fragt beim ersten Start nach. Wird sie abgelehnt, findet die App den Mac nicht. Dafür braucht es einen erklärenden Bildschirm und einen Hinweis auf die Einstellungen.
- **Bluetooth-Leistung:** Latenz und Flüssigkeit des Laserpointers über Bluetooth messen.
- **Hintergrund und Sperre:** Bei Displaysperre oder App-Wechsel trennt iOS die Verbindung. Schnelle automatische Wiederverbindung mit Statusabgleich ist Pflicht.
- **Zwei Kanäle:** Befehle und Bilder zuverlässig und in Reihenfolge (reliable). Laserpointer-Koordinaten schnell ohne Wiederholung (unreliable), da ein verlorener Punkt nicht stört.

### 9.3 Weitere Punkte

- **App Store und Sandbox:** Eine Mac-App im App Store braucht für die Steuerung anderer Programme eine Sonderfreigabe (Apple-Events-Ausnahme), die Apple streng prüft. Einfacher: Mac-App direkt verteilen, signiert und notarisiert.
- **Entwicklerkonto:** Ohne bezahltes Apple-Konto läuft eine selbst installierte iOS-App nur 7 Tage. Für den Alltag nötig: Apple Developer Program, 99 $ pro Jahr.
- **Animationen und Videos:** Exportierte Folienbilder zeigen den Endzustand. Schrittweise Aufbauten und eingebettete Videos sieht man am Handy anders als am Beamer.
- **PowerPoint-Updates:** Microsoft ändert die AppleScript-Schnittstelle gelegentlich. PowerPoint-Version erkennen und bei Fehlern eine klare Meldung zeigen.
- **Akku:** Dauerhaft eingeschaltetes Display, Funkverbindung und schnelle Laserpointer-Updates kosten Strom. Bei einer Doppelstunde spürbar, daher Updates drosseln und Helligkeit beachten.

### 9.4 Ergänzungen vor der Umsetzung

- **Mehrere Bildschirme:** Die Mac-App erkennt den Beamer-Bildschirm (den mit der Bildschirmpräsentation) und legt das Laserpointer-Overlay nur dort an, nicht auf den Laptop mit der Referentenansicht. Manuelle Auswahl in der Menüleiste als Rückfall.
- **Sonderfälle PowerPoint:** Ausgeblendete Folien beim Zählen und Blättern überspringen. Bei mehreren offenen Präsentationen die aktive bzw. laufende wählen. Klare Meldung, wenn PowerPoint nicht läuft oder keine Präsentation offen ist.
- **Mac wach halten:** Während der Präsentation Ruhezustand und Bildschirmschoner verhindern (IOPMAssertion).
- **iOS wach halten:** Im Präsentationsmodus die automatische Sperre abschalten (isIdleTimerDisabled = true), beim Verlassen wieder einschalten. Hinweis an den Nutzer, dass das den Akku stärker belastet.
- **Einstellungen:** Farbe und Größe des Laserpointers, Schriftgröße der Notizen, Timer zurücksetzen.
- **Mindestversionen:** iOS/iPadOS 17 und macOS 14.
- **Projektaufbau:** Ein Xcode-Projekt mit drei Teilen: iOS-App, Mac-App und ein gemeinsames Swift Package für Protokoll und Datenmodelle.
- **Abnahmekriterien:** Für jeden Meilenstein festlegen, woran er als fertig gilt (zum Beispiel: Blättern vom iPhone in unter 200 ms sichtbar am Beamer).
- **Reihenfolge:** Erst den AppleScript-Prototyp abschließen (Notizen und Export bestätigt), danach den Rest in einem Zug umsetzen.

### 9.5 Ablauf von Anfang bis Ende

- **Einrichtungsassistent am Mac:** Erklärt beim ersten Start Schritt für Schritt die Berechtigungen (Automatisierung von PowerPoint, gegebenenfalls Bedienungshilfen) und prüft, ob alle erteilt sind.
- **Export mit Fortschritt:** Bei großen Präsentationen zeigt das iPhone den Exportfortschritt. Bereits fertige Folien sind sofort nutzbar.
- **Nur ein Steuergerät:** Verbinden sich mehrere Geräte, darf nur das gekoppelte Gerät steuern. Andere werden abgewiesen.
- **Ende der Präsentation:** Nach der letzten Folie oder beim Beenden kehrt das iPhone zum Startbildschirm zurück und schaltet die automatische Sperre wieder ein.
- **Synchronität bei Steuerung von zwei Seiten:** Der Mac ist die einzige Quelle der Wahrheit. Das iPhone sendet nur Befehle und zeigt die Folie erst an, wenn der Mac slideChanged meldet. Blättern am Laptop, per Tastatur oder Presenter-Klicker wird vom Mac erkannt (Polling ca. 300 ms) und sofort ans iPhone gemeldet. Bei schnellen Befehlen von beiden Seiten gilt immer der tatsächliche Stand in PowerPoint; jede Statusmeldung enthält Foliennummer und Animationsschritt. Nach einer Wiederverbindung fordert das iPhone den aktuellen Stand neu an.

### 9.6 Nächster Schritt

- [ ] Prototyp: per AppleScript blättern, Foliennummer abfragen, Notizen auslesen, Folien als Bilder oder PDF exportieren
