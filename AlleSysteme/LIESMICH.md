# Folienheld für alle Systeme

Die zweite, gemeinsame App, unabhängig von der jetzigen in `iOS/`, `Mac/` und `Shared/`. Handys (iPhone, iPad, Android) sind die
Fernbedienung, Rechner (Mac, Windows) empfangen und steuern PowerPoint. Bisher gibt es nur den Kern: die Verbindung zwischen beiden.
Der Wegwerf-Prototyp dazu mit allen Messungen an echten Geräten liegt in `Prototype/AlleSysteme`.

- `Kern`: Nachrichten, Kopplung, Verschlüsselung, Finden und Wiederverbinden. .NET 10 ohne fremde Pakete, ohne Oberfläche.
- `Pruefung`: alle Prüfungen, ohne Geräte. `./pruefen.sh` (rund 30 s), `./pruefen.sh Routes` für einen Teil.
- `Pruefung.iOS`: dieselben Prüfungen im iPhone-Simulator, nur ohne die echte Bonjour-Suche. `./simulator.sh` (rund 40 s).
  Nicht gleichzeitig mit `pruefen.sh`, denn beide benutzen dieselben Anschlüsse.
- Unter Windows laufen sie bei GitHub, nach jedem Hochladen des Zweigs `alle-systeme` (`.github/workflows/kern-windows.yml`).

## So benutzen ihn die Apps

`Phone` am Handy: `Start()` beim Öffnen, `Stop()` beim Verlassen, `Scan(text)` mit dem Inhalt des QR-Codes.
`Computer` am Rechner: `Run(ct)` einmal, `Pair()` zeigt in `Code` den Inhalt des QR-Codes, `Answer(frage, ja)` bestätigt die Zahl.
Beide: `Send`, `Received`, `Changed` (Anzeige auffrischen) und `Joined` (neue Verbindung: Der Rechner schickt alles, das Handy bittet um
fehlende Bilder). Bluetooth bringt jede App selbst mit: der Rechner über `Bluetooth`, das Handy über `Serve(wire)`, beide mit `Packets`.
Was sich ein Gerät merkt, bekommt die App über `save` und legt es im Schlüsselspeicher des Systems ab.

## Verbindung

Das Handy wartet, der Rechner verbindet sich zu ihm, denn Windows erlaubt es ohne Adminrechte nur so herum. Wege: letzte Adresse, Bonjour,
Hotspot (das Handy ist dann das Standardgateway), eingetippte Adresse und Bluetooth. WLAN hat Vorrang: Bluetooth beginnt erst, wenn dort
1,5 s lang niemand antwortet, oder sofort, wenn das WLAN eben abriss oder es zuletzt schon über Bluetooth lief.

Steht die Verbindung über Bluetooth, sucht der Rechner im WLAN weiter und wechselt ohne Lücke: Die neue Verbindung steht, bevor die alte
endet, und kein Befehl geht verloren oder kommt doppelt. Riss das WLAN vorher ab, wartet er damit 1 Minute.

Reißt eine Verbindung ab, sind Befehle aus den letzten 4 s womöglich verloren, obwohl `Send` schon true lieferte. Nachgeholt wird nichts,
denn ein verspätetes „Weiter“ wäre schlimmer als keins. Das Handy zeigt deshalb immer an, was der Rechner meldet (`State`, `Classes`), auch
bei der Mitarbeit, und nicht, was es selbst geschickt hat.

Hört eine Seite 4 s lang nichts, ist die Verbindung tot. Der Rechner sendet im WLAN alle 100 ms ein Lebenszeichen, mit Laserpointer alle
30 ms, sonst schläft unter Windows der WLAN-Adapter ein. Über Bluetooth und vom Handy aus kommt nur eins je Sekunde.

Ein Handy bedient einen Rechner. Ein anderer gekoppelter bekommt „belegt“ und fragt alle 2 s wieder, bis das Handy frei ist oder man ihn dort
wählt (`Choose`). Fremde Handys, etwa die von Kollegen, fragt ein Rechner immer seltener, am Ende alle 10 s.

## Kopplung und Verschlüsselung

Verfahren: [Noise](https://noiseprotocol.org/noise.html) mit P-256, AES-256-GCM und SHA-256, alles aus der Kryptografie des jeweiligen Systems.
Der genaue Aufbau der ersten Nachrichten steht in `Kern/Greeting.cs`.

**Gekoppelte Geräte** (Muster NNpsk2) teilen ein zufälliges Geheimnis. Es beweist beiden, mit wem sie sprechen. Dazu kommt je Verbindung ein
frischer Schlüsseltausch: Wer das Geheimnis später stiehlt, kann Mitgeschnittenes trotzdem nicht lesen. Der Rechner nennt sich fremden Geräten
gegenüber nicht: Er schickt nur Kennungen, die jedes Mal anders aussehen und die nur sein Handy erkennt.

**Koppeln** (Muster KNpsk2): Der Rechner zeigt einen QR-Code mit einem Einmal-Geheimnis und seinem öffentlichen Schlüssel, beide für jeden
Code neu. Das Handy liest ihn, der Rechner findet es, beide zeigen dieselbe vierstellige Zahl, und am Rechner bestätigt man sie. Das
dauerhafte Geheimnis entsteht erst dabei und steht nie in einem QR-Code.

Den Code sieht am Beamer womöglich die ganze Klasse. Wer ihn abfotografiert,
- kann sich nicht als der Rechner ausgeben, denn dessen geheimer Schlüssel steht nicht darin;
- kann sich als Handy melden, aber dann zeigt das eigene Handy keine Zahl. Ein Code gilt für ein Handy, nach „Nein“ kommt ein neuer.
  Deshalb gehört in die Frage am Rechner: „Zeigt dein Handy 1234?“

Eintippen kann man den Code nicht (151 Zeichen), das Handy braucht also eine Kamera.

## Nachrichten

Alle stehen in `Kern/Messages.cs`. Unbekannte Arten und Felder werden übergangen, damit alte und neue Versionen miteinander können. Geht es
gar nicht mehr, erfahren beide Seiten, welche App zu alt ist (`Outdated`). Das Handy merkt es auch an einem QR-Code, den es noch nicht kennt.

**Vor der ersten Veröffentlichung entscheiden:** Ändert sich einmal der Aufbau der allerersten Nachrichten (`Format` in `Kern/Greeting.cs`),
merken gekoppelte Geräte das bisher nicht. Sie finden sich dann einfach nicht mehr.

Eiliges (Befehle, Stand) überholt Großes (Folienbilder, Notizen, Sitzpläne), das in Stücken geht. Vom Laserpointer zählt nur der neueste Punkt.

## Was geprüft ist und was nicht

Geprüft auf dem Mac, im iPhone-Simulator und unter Windows (bei GitHub, Windows Server mit Intel/AMD und Windows 11 mit ARM): offizielle Noise-Testdaten für beide Muster; dieselben Muster mit P-256 gegen eine zweite,
unabhängige Umsetzung mit Apples CryptoKit (`Pruefung/gegenprobe.swift`); jedes veränderte, wiederholte, verschluckte oder vertauschte
Paket fällt auf; Angriffe mit abfotografiertem Code; Störer; Funkloch; 20-mal zurück in die App; Wechsel der Wege; zwei Handys, zwei Rechner;
alte und neue Version. Auf 18 absichtlich eingebaute Fehler schlugen die Prüfungen jedes Mal an.

Noch offen, weil dafür Geräte oder die fertigen Apps nötig sind:
- **Ein echter Windows-PC:** Bei GitHub spricht der Rechner nur mit sich selbst, ohne WLAN, Bluetooth und PowerPoint. Auf einem PC mit
  Smart App Control läuft der Kern erst mit Signatur, die Sperre lässt unsignierte Programme nicht zu.
- **Echtes Bluetooth:** Es ist hier nachgebildet, mit 40 KB/s und den Eigenheiten des iPhones. Den Anschluss an das System gibt es noch nicht.
- **Echtes iPhone und Android:** Für das iPhone baut der Kern ohne Warnung, gelaufen ist er dort noch nicht.
- **Echtes WLAN:** Das Handy sendet nur noch ein Lebenszeichen je Sekunde, im Prototyp waren es zehn. Ob der Laserpointer damit genauso
  flüssig bleibt, ist neu zu messen, ebenso, was der Takt des Rechners den Akku des Handys kostet.
- Eine Prüfung durch Fachleute hat die Verschlüsselung nicht hinter sich.

## Für die Apps vormerken

Bluetooth:
- Eigene UUIDs, nicht die des Prototyps. Sonst antworten auch alte Proben.
- Zwei Geräte haben nur eine Funkverbindung miteinander. Am Rechner muss `Open` deshalb scheitern, solange zu diesem Handy schon eine Leitung
  offen ist. Endet `Pump`, trennt der Rechner.
- Ein iPhone kann nicht trennen. Meldet sich ein Rechner neu an, bekommt er neue `Packets`.
- Läuft die Verbindung über Bluetooth, macht sich das Handy nicht weiter bemerkbar, außer es hat gerade einen Code gelesen. Sonst fragt der
  Rechner es auch dann, wenn er ein zweites Handy koppelt, und stört die laufende Verbindung.
- Windows: Bluetooth auf einem Hintergrund-Thread (MTA) anlegen und benutzen, auf dem Oberflächen-Thread kommen Nachrichten oft nicht an.
  Das Geräte-Objekt offen halten, sonst dauert die Rückkehr 3–4 s statt 1 s. Beides gemessen, siehe Prototyp.

Handy:
- `Stop()` erst im Hintergrund aufrufen, nicht schon, wenn ein Systemdialog die App verdeckt. Es bricht sonst eine laufende Kopplung ab.
- iPhone: In `Info.plist` gehören `_folienheld2._tcp` unter `NSBonjourServices` und die Begründungen für lokales Netz, Bluetooth und Kamera.
- Android: Bonjour über den NsdManager anmelden, das kann `Phone` nur auf Apple-Geräten selbst.

Rechner:
- `System.Threading.ThreadPool.UnfairSemaphoreSpinLimit` auf 0 setzen: Mit Laserpointer kostete der Kern auf dem Mac so 6 statt 11 % eines
  Rechenkerns, für beide Seiten zusammen. Die Suche im Leerlauf kostet 1,4 %.
