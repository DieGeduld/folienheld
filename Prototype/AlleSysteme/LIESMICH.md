# Folienheld-Probe: ein Prototyp für alle Systeme

Wegwerf-Prototyp für Schritt 1 des Plans „Folienheld für iPhone, Android, Mac und Windows“. Er beantwortet vor allem eine
Frage: Finden und halten Handy und Rechner in der Schule eine Verbindung, auch ohne den Direktfunk von Apple?

**Nur mit Testfolien benutzen.** Die Verbindung ist unverschlüsselt und ohne Kopplung. Die Probe kennt keine Klassen und
liest nur auf Knopfdruck ein geöffnetes PowerPoint aus. Die jetzige App und ihre Daten bleiben unberührt.

## Aufbau

Das Handy ist immer die Fernbedienung, der Rechner mit PowerPoint empfängt. Nur in den Prüfungen spielt ein Mac auch das Handy.

- `Probe`: gemeinsamer Teil für alle Systeme (Verbindung, Suche, Handy-Ansicht, Laserpointer)
- `Probe.Desktop`: Programm für Mac und Windows
- `Probe.iOS`: App für iPhone und iPad. Android fehlt noch, siehe unten.
- `Probe.Check`: automatische Prüfung
- `Fernzugriff`: öffnet einen Windows-PC für Tests vom Mac aus und schließt ihn wieder
- `Windows`: die Prüfung, die dort läuft (nur Skripte), gestartet mit `./windows.sh`

Das Handy wartet, der Rechner verbindet sich zu ihm. Windows erlaubt es ohne Adminrechte nur so herum. Der Rechner probiert
gleichzeitig: letzte Adresse, Bonjour, Hotspot (dann ist das Handy das Standardgateway) und eine eingetippte Adresse.

**Zweiter Weg: Bluetooth.** Das iPhone bietet sich zusätzlich über Bluetooth LE an (`Probe.iOS/Bluetooth.cs`). Darüber laufen dieselben
Nachrichten, nur in kleinen Stücken (`Probe/Packets.cs`). Am Rechner gibt es das bisher nur als Skript für Windows (`Windows/funk.ps1`),
noch nicht im Programm für Mac und Windows. Lebenszeichen kommen hier nur jede Sekunde, denn der schnelle Takt soll nur WLAN-Adapter
wach halten. Die jetzige App nutzt entgegen ihren Texten kein Bluetooth, sondern WLAN direkt von Gerät zu Gerät: Apples Baustein
dafür [kann seit rund zehn Jahren kein Bluetooth mehr](https://developer.apple.com/forums/thread/809565).

## Bauen und prüfen

- `./pruefen.sh` prüft Verbindung, Suche und Laser-Geste ohne Geräte.
- `./bauen.sh` baut alles nach `ausgabe/`, einzeln mit `mac`, `windows`, `simulator` oder `iphone`.
- `./iphone.sh` bringt die Probe auf das entsperrte iPhone, per Kabel oder über dasselbe WLAN. Der Mac muss dabei entsperrt sein. Das
  kostenlose Profil gilt 7 Tage, also kurz vor dem Schultest noch einmal aufrufen.

## Tests mit Geräten

**Zu Hause: iPhone und Mac**
1. `./iphone.sh`, dann `ausgabe/Folienheld-Probe.app` öffnen. Auf beiden Geräten „Lokales Netzwerk“ erlauben.
2. Beide verbinden sich von selbst. Danach misst das iPhone 3 Sekunden lang den Laserpointer.
3. „Testfolie im Vollbild“ öffnen, am iPhone den Finger auf der Folie halten und bewegen. Fühlt es sich an wie die jetzige App?
4. App mehrmals verlassen und wieder öffnen, iPhone sperren und entsperren („Rückkehr in die App“ im Protokoll).
5. App ganz beenden (nach oben wischen) und neu öffnen, im Vergleich zur jetzigen App („Kaltstart der App“ im Protokoll). Die
   jetzige braucht dafür auf dem iPhone 13 rund 1 Sekunde.
6. Persönlichen Hotspot am iPhone einschalten und den Mac damit verbinden.

**In der Schule: iPhone und Mac**
1. Beide ins Schul-WLAN, beide Programme öffnen, 10 Sekunden warten.
2. Keine Verbindung? Adresse vom iPhone am Mac eintippen und „Adresse verwenden“.
3. Immer noch nicht? Im Browser des iPhones die „Browser-Adresse“ öffnen, die der Mac anzeigt.
   - „Klappt!“ erscheint nicht: Das WLAN trennt die Geräte voneinander.
   - „Klappt!“ erscheint: Das WLAN ist in Ordnung. Dann liegt es an der Probe oder an der Erlaubnis „Lokales Netzwerk“, und das
     Ergebnis zählt nicht als Nein.
4. Dasselbe mit dem Hotspot des iPhones.

**Zu Hause: Windows-PC, vom Mac aus gesteuert**
1. `./bauen.sh fernzugriff`, dann den Ordner `ausgabe/Fernzugriff` per USB-Stick auf den PC bringen.
2. Am PC `Einrichten.cmd` doppelt anklicken und die Nachfrage von Windows mit „Ja“ beantworten. Das installiert den SSH-Server von
   Microsoft, erlaubt nur den Schlüssel dieses Macs (kein Passwort) und nur Zugriffe aus dem eigenen Netz.
3. PC entsperrt lassen und PowerPoint schließen. Dann am Mac mit Name und Adresse aus der letzten Zeile:
   `./windows.sh name@192.168.1.23`. Dauert rund eine Minute, solange nichts anfassen. Mit `netz` dahinter läuft nur der Teil ohne
   PowerPoint, der stört auch bei der Arbeit am PC nicht. Mit `iphone` dahinter spielt ein echtes iPhone das Handy: Probe dort vorher
   ganz beenden und neu öffnen, denn sie misst den Laserpointer nur einmal je Start. Mit `laser` dahinter geht es um den Laserpunkt über
   einer laufenden Show.
4. Laserpointer von Hand, auch ohne Fernzugriff: `Laserpointer-Test.cmd`, `laser.ps1` und `gemeinsam.ps1` aus `Windows/` in einen Ordner
   auf dem PC legen. PowerPoint schließen und am Mac die Probe beenden, denn das iPhone nimmt nur einen Rechner an.
   `Laserpointer-Test.cmd` doppelt anklicken, dann am iPhone die Probe öffnen. Esc am PC beendet den Test. Neu verbinden dauert hier bis
   zu 3 s, weil das Skript die Wege nacheinander versucht statt gleichzeitig wie die Probe.
5. Dasselbe über Bluetooth: zusätzlich `funk.ps1` und `Laserpointer-Bluetooth.cmd` in den Ordner legen und Bluetooth auf beiden Geräten
   einschalten. Koppeln muss man sie nicht. Dieser Test nimmt nie das WLAN. Zur Gegenprobe am iPhone das WLAN ausschalten. Vom Mac aus misst
   `./windows.sh name@192.168.1.23 bluetooth` ohne PowerPoint und `… bluetoothlaser` über einer laufenden Show.

Der Mac darf danach auf dem PC alles, was das angemeldete Konto darf, bei einem Administratorkonto also alles. Nach „Neu starten“
ist der Zugang zu, bis `Einrichten.cmd` wieder läuft. „Herunterfahren“ reicht wegen des Schnellstarts von Windows womöglich nicht. `Entfernen.cmd` nimmt alles zurück; übrig bleiben höchstens der Ordner
`C:\ProgramData\ssh` und ein leerer Ordner `.ssh`.

`windows.sh` erzeugt zwei Testpräsentationen, steuert damit PowerPoint und prüft an der Farbe auf dem Bildschirm, ob die richtige
Folie zu sehen ist. Danach sucht der PC das Handy, das hier der Mac spielt. Die Probe selbst läuft dabei nicht: Smart App Control, eine
Schutzfunktion von Windows 11, blockiert unsignierte Programme und kennt keine Ausnahmen. Nicht umgehen, nur melden.

Wo Smart App Control aus ist, muss die Probe über die Aufgabenplanung starten (Anmeldung „Interactive“, Rechte „Limited“). Direkt über
SSH gestartet läuft sie unsichtbar und findet PowerPoint nicht. `--powerpoint` prüft ohne Klick und beendet PowerPoint danach ohne zu
speichern. Es arbeitet nur, wenn allein eine Präsentation offen ist, deren Name mit „Folienheld-Test“ beginnt.

**Von Hand: Windows-PC mit einem Konto ohne Adminrechte**, denn die App ist für Kollegen gedacht, deren PCs wir nicht kennen
1. `ausgabe/Folienheld-Probe.exe` auf einen USB-Stick kopieren und starten. Warnt Windows vor einer unbekannten App: „Weitere
   Informationen“, dann „Trotzdem ausführen“. Nennt die Meldung Smart App Control, startet die Probe auf diesem PC nicht.
2. Fragt die Firewall nach einer Erlaubnis, „Abbrechen“ wählen und notieren, dass sie gefragt hat.
3. iPhone ins selbe WLAN, Probe öffnen, 10 Sekunden warten. Keine Verbindung? Adresse eintippen, danach mit dem Hotspot versuchen.
4. Eine Testpräsentation mit mindestens drei Folien öffnen, dann „PowerPoint prüfen“.

Jeder Start schreibt ein Protokoll, zu finden über „Protokoll zeigen“. Es enthält Adressen im lokalen Netz, aber keine Namen und
keine Inhalte aus PowerPoint.

## Stand 24.12.2026

**Echtes iPhone 13 gegen Mac und Windows-Laptop**, alle im WLAN, das der Mac freigibt (kein Router dazwischen):
- Kaltstart bis verbunden: 0,9 s, bei Wiederholungen kurz danach 0,29 bis 0,34 s (7-mal). Die jetzige App braucht rund 1 s. Der allererste
  Start nach der Installation dauerte 5,4 s.
- Rückkehr in die App: verbunden in 0,02 bis 0,26 s (6 von 6). Kein ungewollter Abbruch.
- 16 Folienbilder (1,3 MB) in 0,1 bis 0,2 s geladen.
- Laserpointer hin und zurück: zum Mac meist 5 bis 10 ms, höchstens 30 ms; zum Windows-Laptop meist 7 ms, höchstens 68 ms.
- Laserpointer von Hand, iPhone gegen Windows-Laptop über einer PowerPoint-Show (`laser.ps1`): Urteil des Nutzers „geht gut, das Delay ist
  schön klein“. Gemessen dabei: meist 11 bis 16 ms, einzelne Ausreißer bis 230 ms; der allererste Strich hing mit 117 ms.
- Windows findet das iPhone über Bonjour in 26 von 30 Suchen von je 0,6 s, meist nach 0,3 s. Auf Windows geprüft mit Skripten.

**Bluetooth mit echtem Funk**, iPhone 13 gegen denselben Windows-Laptop, beide nebeneinander, am PC als Skript (`funk.ps1`):
- Laserpointer hin und zurück: meist 29 bis 31 ms, 95 % unter 49 bis 57 ms, höchstens 65 ms, auch über einer laufenden Show. Der Punkt
  liegt an der richtigen Stelle.
- Von Hand über einer PowerPoint-Show: Urteil des Nutzers zu Laserpointer und Blättern „läuft sehr schön“. Gemessen dabei: mit dem Finger
  meist 34 ms, höchstens 81 ms, Folienbilder in 0,45 bis 0,6 s, kein Abbruch.
- Folienbilder: 30 bis 55 KB/s, egal ob ein oder vier Stücke gleichzeitig unterwegs sind. Mit 640 Punkten Breite dauert eine einfache Folie
  rund 1 s und ein Bild von 76 KB 1,4 bis 2,5 s, mit 1280 Punkten (193 KB) 4 bis 6 s. Die richtige App braucht hier kleinere Bilder.
- Suche: in jedem Durchgang 5 von 5, meist nach 0,2 bis 0,3 s. Erstes Verbinden: 1 bis 1,6 s, mit gekoppeltem iPhone rund 3 s.
- Rückkehr in die App nach 1 bis 5 s: verbunden in 0,3 bis 1,1 s (5 von 5). Dafür hält der PC die Leitung offen, indem er das
  Geräteobjekt nicht schließt. Sonst legt Windows nach einigen Sekunden auf, und es dauerte bis zu 3,8 s.
- Eine Kopplung ist nicht nötig: Verbinden, Laserpunkt und Folienbilder liefen auch ohne. Ab der Mitte der Messungen war das iPhone mit
  dem Laptop gekoppelt. Schnelles Wiederverbinden ist seit der Korrektur (siehe Falle) nur gekoppelt geprüft.
- Offen: schnelles Wiederverbinden ohne Kopplung, Klassenraum (Abstand, viele fremde Geräte).
- **Falle unter Windows:** Auf einem Oberflächen-Thread (STA) blieben die Nachrichten des iPhones aus, sobald es gekoppelt war oder das
  Skript schnell neu verband. Windows stellt sie dort erst zu, wenn das Programm seine Fensternachrichten abholt. In der richtigen App
  gehört Bluetooth deshalb auf einen Hintergrund-Thread (MTA).

Geprüft auf einem Mac ohne WLAN dazwischen, mit dem iPhone-Simulator und mit der Handy-Ansicht als Mac-Fenster (`--rolle handy`):
- Rückkehr in die App: verbunden in höchstens 0,25 s. Verschwindet das Handy ohne Abschied, fällt das nach 4 s auf.
- Kaltstart: als Mac-Fenster 0,7 bis 0,8 s (15 von 15). Im Simulator, dort nur als langsame Testfassung, meist rund 3 s, einmal
  12,8 s auf einem stark ausgelasteten Mac. Das echte iPhone ist viel schneller, siehe oben.
- 16 Folienbilder (1,3 MB) in höchstens 0,1 s geladen.
- Laserpointer hin und zurück: als Mac-Fenster meist unter 1 ms, im Simulator je nach Auslastung des Macs 0 bis 20 ms.

Aufgefallen:
- Das Mac-Programm startet nicht, solange alle Bildschirme schlafen (Avalonia, Fehler -6661). Läuft es schon, stört das nicht.
- Es braucht 200 bis 290 MB Speicher, die jetzige Mac-App rund 70 MB. Das ständige Suchen kostet 2 bis 7 % Prozessorzeit; die
  richtige App muss seltener suchen.

Windows-Laptop (Windows 11 Home 25H2, PowerPoint 365), im WLAN des Macs, der zugleich Handy und Hotspot spielt. Mit Skripten geprüft:
- Smart App Control ist an und blockiert `Folienheld-Probe.exe` (Ereignis 3077).
- PowerPoint lässt sich steuern wie am Mac, alle 19 Schritte ohne Fehler: an ein laufendes PowerPoint anhängen, Notizen, ausgeblendete
  Folien, Klickschritte, Folienbilder, Start und Ende, Weiter, Zurück, Schwarz und eine Präsentation starten, die nicht vorn liegt.
  Auch direktes Springen geht, am Mac braucht das einen Umweg. Springen, Zurück und Schwarz sind nach 17 bis 40 ms zu sehen, der
  Start der Show nach rund 1 s. Ein Folienbild dauert höchstens 0,1 s, eine Abfrage des Zustands 0,5 ms.
- Suche und Verbindung klappen ohne Adminrechte und ohne Freigabe in der Firewall, auch im Profil „Öffentlich“: Bonjour in allen
  Durchgängen 10 von 10, meist in 0,02 bis 0,3 s; über das Gateway meist 6 bis 13 ms.
- Der Laserpunkt liegt an der richtigen Stelle über der laufenden Show und verschwindet beim Loslassen. Blättern vom Handy aus, Neuverbinden
  nach einem Abbruch und das Ende durch Esc klappen auch (`laser.ps1`, gezeichnet mit Bordmitteln von Windows, Handy nachgestellt).
- Am 25.12.2026 nachgemessen, 0 Fehler (`anhaengen.ps1`, `nebenwirkungen.ps1`):
  - PowerPoint meldet sich 1,4 s nach dem Start bei Windows an, auch wenn es vorn bleibt. Hält ein Programm nur einen Verweis darauf fest,
    läuft es nach dem Schließen unsichtbar weiter; nach dem Loslassen endet es in 2,4 s.
  - Nach der letzten Folie ist `State` 5 und `View.Slide` leer. Zurück führt auf die letzte Folie, noch einmal Weiter beendet die Show.
  - `SlideShowWindow.HWND` ist leer, das Fenster findet man über die Klasse `screenClass`.
  - „Last Save Time“ ist zuverlässig, bei nie gespeicherten Präsentationen gibt es einen Fehler. Die heißen alle „Präsentation1“.
  - In der geschützten Ansicht ist `Presentations.Count` 0 und `ProtectedViewWindows.Count` 1.
  - Lesen, Bilder, Show, Springen und Schwarz lassen die Datei unverändert. Nur `NotesPage` legte bei Folien ohne Notizen eine Seite an, davor
    schützt `HasNotesPage`. Springen und Weiter heben Schwarz auf.
- Startet ein Skript die Show, während am PC ein anderes Programm vorn ist, bleibt sie dahinter. Die richtige App muss sie selbst nach vorn
  holen, so wie `laser.ps1`.
- **Der WLAN-Adapter schläft beim Empfangen ein**, auch entsperrt und am Netzteil. Sendet das Handy nach 1 s Funkstille zuerst, kommt
  das am PC meist erst nach 0,2 s an, höchstens nach 0,6 s. Das trifft den Laserpunkt und jedes „Weiter“. Gegenmittel: Der PC sendet
  Lebenszeichen. Die Verspätung ist dann höchstens etwa so lang wie deren Abstand. Laserpunkt hin und zurück:

  | Lebenszeichen vom PC | Durchgänge | meist | 95 % unter | höchstens |
  |---|---|---|---|---|
  | keine | 7 | 4 bis 179 ms | 94 bis 533 ms | 595 ms |
  | alle 100 ms | 12 | 3 bis 58 ms | 8 bis 90 ms, einmal 526 ms | 124 ms, einmal 661 ms |
  | alle 50 ms | 3 | 4 bis 7 ms | 40 bis 41 ms | 46 ms |
  | alle 30 ms | 8 | 3 bis 5 ms | 6 bis 27 ms | 71 ms |

  Die Probe sendet deshalb alle 100 ms und alle 30 ms, solange der Laserpointer an ist. Was das den Akku des Handys kostet, ist offen.

`Einrichten.cmd` ist auf diesem Laptop gelaufen, `Entfernen.cmd` bisher nur in einem nachgebauten Windows.

Noch nie ausgeführt: das Windows-Programm selbst, Bluetooth am Mac und über mehrere Meter, Android, WLAN über einen Router, Schul-WLAN, Hotspot
eines Handys, Vollbild am Mac.

## Android

Kommt später. Dafür fehlen noch ein Testgerät, Googles Android SDK (mit eigenen Lizenzbedingungen) und ein passendes Java. Die Anmeldung im WLAN läuft dort
über den NsdManager, alles andere ist gemeinsam.

## Aufräumen

Der Ordner lässt sich ersatzlos löschen. Die Werkzeuge liegen in `~/Library/Developer/Folienheld`, Protokolle vom Mac in
`~/Library/Application Support/Folienheld-Probe`.
