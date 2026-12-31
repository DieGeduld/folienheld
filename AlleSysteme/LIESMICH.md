# Folienheld für alle Systeme

Seit Version 0.5.0 ist das hier *die* App Folienheld. Handys (iPhone, iPad, Android) sind die Fernbedienung, Rechner (Mac, Windows) empfangen und
steuern PowerPoint. Es sind zwei Programme: `Handy` und `Rechner`. Gemeinsam haben sie nur `Kern`, und jedes bekommt seine Updates für sich.
Verschiedene Versionen verstehen sich (siehe „Nachrichten“). Die erste App nur für Mac, iPhone und iPad in `iOS/`, `Mac/` und `Shared/` ist eine
eigene: Mit dieser hier versteht sie sich nicht.
Der Wegwerf-Prototyp dazu mit allen Messungen an echten Geräten liegt in `Prototype/AlleSysteme`.

- `Kern`: Nachrichten, Kopplung, Verschlüsselung, Finden und Wiederverbinden. .NET 10 ohne fremde Pakete, ohne Oberfläche.
- `Funk`: Bluetooth für iPhone und iPad (`PhoneRadio`) und für den Mac (`ComputerRadio`), dazu die Anmeldung bei Bonjour für Android
  (`Announcement`). Bluetooth für Windows steht in `Rechner.Windows`, für Android in `Handy.Android`.
- `Rechner`: die App am Rechner, soweit sie auf jedem System gleich ist, mit Fenstern in Avalonia. `Station` ist alles ohne Oberfläche.
- `Rechner.Windows`: was Windows anders macht. `./windows-bauen.sh` baut die App auf dem Mac nach `ausgabe/windows/Folienheld`.
- `Rechner.Mac`: was der Mac anders macht. `./mac-bauen.sh` baut und signiert die App (rund 30 s), `./mac-paket.sh` macht daraus das DMG zum
  Weitergeben, `./mac-update.sh` prüft das Update an einer Kopie (knapp 2 Minuten). PowerPoint muss zum Bauen nur installiert sein, wenn sich
  `powerpoint.applescript` geändert hat; die neue Übersetzung (`powerpoint.scpt`) gehört dann mit hochgeladen. Bis 0.4.0
  hieß sie „Folienheld-Test“. Neben der ersten Mac-App laufen lassen sollte man sie nicht: Beide benutzen dieselben Ordner.
- `Handy`: die App am Handy, soweit sie auf jedem System gleich ist, ebenfalls in Avalonia. `Remote` ist alles ohne Oberfläche.
- `Handy.iOS`: was iPhone und iPad anders machen: Schlüsselbund, Kamera, Vibration. `./handy.sh` baut die App und prüft sie im
  iPhone-Simulator gegen die App am Rechner (gut 1 Minute, Bilder in `ausgabe/bilder-simulator`), `./handy.sh "iPad (A16)"` am iPad.
  `./geraet.sh "iPhone 13" app` baut und signiert sie fürs echte iPhone (rund 3 Minuten), `installieren-app` bringt sie dorthin. Dort
  heißt sie „Folienheld-Test“ und ersetzt die Testapp, die aus TestFlight bleibt daneben.
- `Handy.Android`: was Android anders macht: Schlüsselspeicher, Kamera samt Lesen des QR-Codes, Bluetooth, Vibration. `./android.sh` baut die App
  so wie zum Ausliefern und prüft sie im Emulator gegen die App am Rechner (gut 1 Minute, Bilder in `ausgabe/bilder-android`), `./android.sh funk`
  dasselbe über simuliertes Bluetooth. Mit `GERAET=folienheld-alt` davor läuft beides auf dem ältesten Android, das sie annimmt; das hat im
  Emulator kein Bluetooth. Die fertige App liegt danach unter `ausgabe/android/bin/Handy.Android/release` (`…-Signed.apk`, 17 MB).
- `Pruefung`: alle Prüfungen, ohne Geräte. `./pruefen.sh` (rund 30 s), `./pruefen.sh Routes` für einen Teil.
- `Pruefung.iOS`: dieselben Prüfungen im iPhone-Simulator, nur ohne die echte Bonjour-Suche. `./simulator.sh` (rund 40 s).
  Nicht gleichzeitig mit `pruefen.sh`, denn beide benutzen dieselben Anschlüsse.
- `Pruefung.Android`: dieselben Prüfungen im Android-Emulator, mit der echten Bonjour-Suche. `./android.sh kern` (gut 1 Minute). Dort liegt auch
  `funk.py`, der Bluetooth-Teil eines Rechners für den simulierten Funk des Emulators.
- `Pruefung.Mac`: Gegenstelle für ein echtes iPhone. `./geraet.sh "iPhone 13" bauen installieren WlanTraffic` und so weiter, die Schritte
  stehen oben im Skript. Die Testapp heißt auf beiden Geräten „Folienheld-Test“.
- `Pruefung.Rechner`: Prüfungen beider Apps, ohne Geräte und ohne PowerPoint. `./pruefen-rechner.sh` (rund 15 s),
  `./pruefen-rechner.sh Remote Busy` für einzelne Teile. Bilder aller Fenster und aller Ansichten am Handy liegen danach in
  `ausgabe/bin/Pruefung.Rechner/release/bilder`. Geht auch gleichzeitig mit `pruefen.sh`.
- `Lizenzen.txt`: welche Software von anderen in welcher App steckt, samt den Lizenztexten. Beide Apps zeigen sie unter „Lizenzen“ (`Rechner/About.cs`),
  jede nur ihren Teil. Ändern sich Pakete, schreibt `./lizenzen.py` sie neu; `pruefen-rechner.sh` meldet, wenn sie nicht mehr passt.
- **Bei GitHub** läuft nach jedem Hochladen `.github/workflows/alle-systeme.yml`, auf jedem Zweig. Unter Windows laufen dort beide Prüfungen, dazu
  kommt, was es nur unter Windows gibt, und `start.ps1` startet, bedient und aktualisiert die fertige App. Der Mac baut seine App und sieht nach,
  ob sie startet; für iPhone und Android wird nur gebaut. Geprüft werden sie hier mit `handy.sh` und `android.sh`. Mac und iPhone baut GitHub nur
  auf `main`, denn Mac-Maschinen sind dort knapp. Steht bei `apple` „Cancelled“ ohne einen einzigen Schritt, war keine frei: „Re-run failed jobs“.
  Die fertigen Apps für Windows, Mac und Android hängen 5 Tage lang am Durchlauf, laden kann sie jeder mit einem Konto bei GitHub. Sie sind nur zum
  Ausprobieren: ohne Zertifikat, deshalb warnen Windows und macOS davor, und unter Android muss man die vorige zuerst löschen, denn jeder Bau hat dort
  einen eigenen Schlüssel. Die Mac-App von dort nicht auf dem Mac öffnen, auf dem schon die eigene läuft: Beide teilen sich Ordner und Schlüsselbund.
- `global.json` legt die Fassung von .NET fest, damit GitHub und der Mac dasselbe bauen. Die Werkzeuge für Handys stehen absichtlich nicht darin:
  Mit ihnen ließe sich nirgends mehr bauen, wo sie fehlen. Die passende Fassung ist 10.0.405.2.

## So benutzen ihn die Apps

`Phone` am Handy: `Start()` beim Öffnen, `Stop()` beim Verlassen, `Scan(text)` mit dem Inhalt des QR-Codes.
`Computer` am Rechner: `Run(ct)` einmal, `Pair()` zeigt in `Code` den Inhalt des QR-Codes, `Answer(frage, ja)` bestätigt die Zahl.
Beide: `Send`, `Received`, `Changed` (Anzeige auffrischen) und `Joined` (neue Verbindung: Der Rechner schickt alles, das Handy bittet um
fehlende Bilder). Bluetooth kommt von außen dazu, weil jedes System es anders macht: am Rechner über `Bluetooth`, am Handy über
`Serve(wire)` und `Findable`, beide mit `Packets`. Auf Apple-Geräten genügen dafür `new PhoneRadio(phone)` und `Bluetooth = radio.Scan`.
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
wählt (`Choose`). So ein Wunsch gilt 20 s, und so lange ist das Handy auch über Bluetooth auffindbar, obwohl es schon verbunden ist. Kommt der
andere nicht, bleibt es beim bisherigen. Reißt die Verbindung ab, hält das Handy dem bisherigen Rechner 8 s lang den Platz frei, nach der
Rückkehr in die App 5 s. Sonst bekäme es, wer gerade zuerst fragt. Verabschiedet sich der Rechner, darf gleich der nächste. Fremde Handys,
etwa die von Kollegen, fragt ein Rechner immer seltener, am Ende alle 10 s.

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

Eiliges (Befehle, Stand) überholt Großes (Folienbilder, Notizen, Sitzpläne), das in Stücken geht. Die Gegenseite bestätigt jedes Stück, und
nur drei sind zugleich unterwegs. Sonst hortet der Mac für Bluetooth 8 KB, und Eiliges wartet dahinter fast 0,4 s. Vom Laserpointer zählt nur
der neueste Punkt.

## Die App am Rechner

Ein Symbol neben der Uhr, am Mac in der Menüleiste. Ein Klick darauf klappt alles auf (`MainWindow`), wie ein Menü und ohne Titelleiste: unter
Windows über der Uhr, am Mac unter dem Symbol. Nur der Sitzplan hat ein eigenes Fenster, er braucht den Platz. Beim ersten Start steht gleich der
QR-Code da, ein zweiter Start klappt sie auch auf. Adminrechte braucht sie nicht, auch keine Freigabe in der Firewall, denn sie nimmt keine
Verbindungen an.

Zu geht es mit einem Klick daneben, noch einem aufs Symbol oder mit Esc, die App läuft weiter. Beginnt eine Show, klappt es von selbst zu,
sonst stünde es am Beamer über der ersten Folie. Ebenso nach 10 Sekunden, wenn es gar nicht nach vorn kam, etwa nach einem Update. Beim
Koppeln bleibt es offen, bis man abbricht: Sonst wäre der QR-Code weg, sobald sich ein Dialog des Systems davorschiebt. Am Mac zeichnet
`MacDesktop` das Symbol selbst, denn das von Avalonia meldet dort keine Klicks und verrät nicht, wo es steht. Ist dort kein Fenster mehr
offen, gibt `Program` die Tastatur ans vorige Programm zurück, sonst reagierte PowerPoint erst nach einem Klick wieder auf Tasten.

Ist kein Handy verbunden, sucht der Rechner dauernd, und das Fenster sagt, was zu tun ist: Folienheld am Handy öffnen, oder dort wechseln, wenn
es gerade an einem anderen Rechner ist (`Elsewhere`). Einen Knopf zum Verbinden gibt es absichtlich nicht: Ist die App am Handy zu, bewirkte er
nichts, und sonst könnte jemand an einem anderen Rechner das Handy mitten in der Stunde wegholen.

Unter Windows steht sie nur dort, kein Fenster hat einen Knopf in der Taskleiste. Verkleinern gibt es deshalb nicht, davon bliebe nur ein Rest
unten links am Bildschirm. Neue Symbole versteckt Windows hinter dem kleinen Pfeil, und nur der Benutzer kann das ändern. Beim allerersten
Zuklappen sagt deshalb ein kleines Fenster über der Uhr, wo die App zu finden ist (`TrayHint`), außer es läuft gerade eine Show. Rechtsklick aufs
Symbol zeigt ein kleines Menü.

- **Ordner:** unter Windows `%LOCALAPPDATA%\Folienheld` mit `klassen.json` (derselbe Aufbau wie bei der ersten Mac-App), `einstellungen.json`,
  `kopplungen` (von Windows für das Benutzerkonto verschlüsselt) und `protokoll.txt` seit dem letzten Start.
  Am Mac `~/Library/Application Support/Folienheld`, der Schlüssel zu `kopplungen` liegt im Schlüsselbund, dort weiter unter „Folienheld-Test“.
  Den Ordner von früher räumt `MacDesktop` beim ersten Start herüber. Die erste Mac-App hat ihre Klassen am selben Ort, sie sind also gleich da.
  **Zum Ausprobieren nie diesen Ordner nehmen,** darin liegen echte Klassen: die App mit `open --env HOME=…` starten.
- **PowerPoint:** hängt sich nur an ein laufendes an und startet nie selbst eins. Ein Befehl darf höchstens 1,5 s liegen, sonst verfällt er. Ist
  PowerPoint beschäftigt, etwa mit einem offenen Dialog, bleibt der letzte Stand stehen, und das Handy erfährt den Grund. Ist nichts mehr
  offen und kein Fenster zu sehen, hängt sich die App nicht mehr an, sonst könnte sie PowerPoint am Beenden hindern.
- **Folienbilder** entstehen erst, wenn das Handy darum bittet. Neue Kennung, neue Bilder: wenn eine andere Präsentation dran ist, Folien
  dazukommen oder verschwinden, rund 2 s nach dem Speichern und beim Start der Show, falls seither etwas geändert wurde. Was sich beim
  Bearbeiten ungespeichert ändert, sieht das Handy also erst mit der Show.
- **Am Mac** (`MacPowerPoint`, `Rechner.Mac/powerpoint.applescript`) kann PowerPoint weniger. Den Klick verrät es nicht, die App zählt mit, und
  Klicks direkt am Mac fehlen ihr. Folienbilder gibt es nur alle auf einmal als PDF; das dauert 6 bis 9 s, in denen es nichts anderes annimmt.
  Deshalb geschieht es einmal gleich nach dem Lesen, und die letzten 5 PDFs bleiben für den nächsten Start liegen. Wer speichert und sofort
  startet, sieht in dieser Show noch die vorigen Bilder. Ungespeichertes sieht das Handy am Mac gar nicht, Änderungen an einer Datei aus der
  Cloud erst nach dem nächsten Öffnen. Direkt zu einer Folie springt es nur über getippte Ziffern, dafür braucht es die Bedienungshilfen.
- **Klassen:** Kleiner machen lässt sich ein Sitzplan nur, solange kein Name verloren geht. Eine beschädigte Datei wird beiseitegelegt, nie
  überschrieben.

## Aktualisieren und veröffentlichen

**Am Rechner** holt sich die App neue Versionen selbst (`Rechner/Updater.cs`): Unten im Fenster steht die Version, daneben „Nach Updates suchen“
und, wenn es eine neuere gibt, „Jetzt aktualisieren“. Nur auf Knopfdruck, von selbst redet sie mit niemandem im Internet. Während einer Show geht
es nicht.

1. Sie liest bei den Veröffentlichungen auf GitHub `version.txt`: die Nummer, die Prüfsumme für Windows und in der dritten Zeile die für den Mac. Fehlt
   ihre, gibt es die neue Version nur für das andere System. Dann lädt sie `Folienheld-Windows.zip` oder `Folienheld-Mac.zip` in den Ordner `update`
   neben ihren Daten.
2. Sie startet die neue Version von dort, und die meldet sich, sobald sie bereit ist. Kommt binnen 60 s nichts, bleibt alles, wie es war.
3. Erst dann beendet sich die alte. Die neue tritt an deren Stelle und startet dort. Klappt das nicht, läuft wieder die alte. Klassen, Einstellungen und
   Kopplungen liegen anderswo und bleiben.

Den dritten Schritt macht jedes System anders, beide Male in der neuen Version, damit sich Fehler darin beheben lassen (`Handover.cs`). Beide merken
sich das Symbol der App und zeigen es weiter, wenn die neue ein anderes hat. Deshalb sagt sie ihnen am Ende eigens Bescheid.

- **Windows** sperrt manche Dateien. Deshalb probiert die neue Version zuerst, ob es jede ihrer Dateien zulässt. Getauscht wird Datei für Datei, nie der
  Ordner als Ganzes: Manche packen die App mitten in ihre Downloads aus.
- **Am Mac** muss das Paket von unserer Developer ID signiert sein, sonst startet daraus nichts. Getauscht wird die ganze App in einem Schritt, danach
  bekommt eine „Folienheld-Test“ den Namen „Folienheld“, sofern dort nicht schon eine liegt. Kennung und Developer ID müssen gleich bleiben: An ihnen erkennt macOS die App wieder, sonst fragt es alle Erlaubnisse neu. Läuft sie noch aus dem DMG, bittet
  sie, sie zuerst in „Programme“ zu ziehen. Steigt einmal die älteste erlaubte Version von macOS, muss die neue das im `Handover` selbst prüfen, bevor
  sie sich bereit meldet. Bisher fällt es erst beim Start auf, dann kommt die alte zurück.

**Am Handy** darf sich eine App nicht selbst aktualisieren: Apple erlaubt es nur über den App Store, Google für Apps aus dem Play Store nur über diesen.
Kommt die Windows-App in den Microsoft Store, dort `Updates` weglassen: Der Store aktualisiert selbst, und in ihren Ordner darf sie da nicht schreiben.

**Fürs iPhone und iPad über TestFlight:** `./testflight.sh` baut und signiert die App, `./testflight.sh hochladen` schickt genau diesen Bau zu Apple.
Nach etwa einer Viertelstunde bietet ihn die App TestFlight den Testern an, jeden Bau höchstens 90 Tage lang.

- Sie hat die Kennung `at.folienheld.handy`, die bleibt für immer. Die Testbauten aus `geraet.sh` heißen weiter `at.folienheld.pruefung` und
  überschreiben sie deshalb nicht. Für den Rechner sind das zwei Handys, beide muss man koppeln.
- Das Zertifikat verwaltet Apple selbst, auf dem Mac liegt kein Schlüssel. Xcode muss nur mit dem Apple-Konto angemeldet sein.
- In App Store Connect gibt es die App unter dem Namen „Folienheld“. Der lässt sich bis zur ersten Einreichung ändern.

**Eine neue Version veröffentlichen:**

1. `./mac-update.sh` laufen lassen. Ein Fehler im Update ließe sich mit keinem Update mehr beheben.
2. `Version` in `Directory.Build.props` erhöhen, sie gilt für alle Apps. Hochladen, und wenn alles grün ist, einen Tag mit derselben Nummer:
   `git tag v0.5.0 && git push origin v0.5.0`. GitHub prüft noch einmal und legt einen Entwurf mit der geprüften Windows-App an.
3. Auf genau diesem Stand `./mac-bauen.sh && ./mac-paket.sh v0.5.0`: Das hängt die Mac-App an den Entwurf, als DMG und als Paket fürs Update. Es geht nur
   auf dem Mac mit der Developer ID, das Zertifikat soll nicht zu GitHub. Es gilt bis 28.1.2028, dann braucht es ein neues; ältere Versionen
   laufen weiter.
4. Öffentlich wird alles erst mit „Publish release“ auf der Seite der Veröffentlichungen, und erst dann findet es die App.

- **„Latest“ gilt für das ganze Repository.** Wird hier auch die erste App für Mac und iPhone veröffentlicht, dann als „Pre-release“, sonst findet
  die App am Rechner ihre Dateien nicht mehr und hält sich für die neueste. Auch „Mac-App laden“ auf der Webseite führt zu „Latest“.
- **Vertrauen:** Die Prüfsumme erkennt nur beschädigte Dateien. Unter Windows kann deshalb jeder, der dieses Repository verwalten darf, allen eine neue
  Version geben. Das ist so sicher wie das Laden von Hand. Am Mac schützt zusätzlich die Signatur, deren Schlüssel nicht bei GitHub liegt.
- **Der Name in der Signatur:** Wer die Mac-App lädt, kann darin den Namen des Apple-Kontos lesen. Das verlangt Apple so.

## Die App am Handy

Sie sieht aus wie die erste iPhone-App und bedient sich auch so. Anders sind das Koppeln (QR-Code statt Zahl) und der Weg über Bluetooth.

- **Seiten:** `PhoneView` leitet aus `Remote` ab, was zu sehen ist: ohne Rechner die Liste, sonst Start, Show oder Mitarbeit. Reißt die
  Verbindung ab, bleibt der letzte Stand stehen. Notizen lesen geht weiter, nur Befehle sind gesperrt.
- **Mehrere Rechner:** Zur Liste führt auf der Startseite der Knopf „Rechner wechseln oder koppeln“. Nur den Namen des Rechners antippbar zu
  machen, war zu versteckt. In der Liste genügt es, einen anzutippen. Ist er dran, geht sie von selbst zu. „Zurück“ bleibt beim jetzigen und
  sagt einen angefangenen Wechsel ab, sonst spränge das Handy womöglich mitten in der Show noch weg.
- **Folienbilder:** im WLAN alle in 1280 Pixeln Breite, die aktuelle Folie zuerst. Über Bluetooth 640 Pixel und nur die aktuelle und die
  nächsten fünf, bei offener Übersicht alle. Sie liegen im Zwischenspeicher, den das System leeren darf, immer nur die der letzten Präsentation.
- **Erlaubnisse:** Nach der Kamera fragt das System bei „Rechner koppeln“, nach WLAN und Bluetooth erst, wenn der Code gelesen ist. Bis dahin
  bleibt beides aus. Ob eine Erlaubnis fehlt, verrät iOS nicht. Kommt 8 s lang kein Rechner, nennt die App sie deshalb als möglichen Grund.
  Android braucht fürs WLAN keine, für Bluetooth ab Version 12 die für „Geräte in der Nähe“. Danach fragt die App je Start höchstens einmal, ohne
  sie geht alles nur im WLAN.
- **WLAN oder Bluetooth:** Solange ein Gerät fehlt, steht am Handy und am Rechner, dass beide dasselbe WLAN oder eingeschaltetes Bluetooth
  brauchen. Ist Bluetooth am eigenen Gerät aus (`BluetoothOff`), steht stattdessen das da. Nach dem WLAN sehen die Apps nicht: Ob beide im selben
  sind, weiß keine Seite, und mobile Daten, VPN oder virtuelle Netzwerkkarten sähen genauso aus. Ein iPhone weiß es erst, wenn der Code gelesen
  ist, denn schon das Nachsehen löst die Frage nach der Erlaubnis aus. Mit wirklich ausgeschaltetem Bluetooth geprüft am Mac, im
  Android-Emulator und an einem Windows-PC (dort nur `Radio.cs`, nicht das Fenster), am iPhone noch nicht.
- **Zurück-Geste (Android):** schließt die Übersicht oder die Liste, sonst verlässt sie die App. Nur während einer Show tut sie nichts, denn zu
  leicht streift man den Rand.
- **Demo:** „Ohne Rechner ausprobieren“ spielt den Rechner nach, auch für die Prüfer der App Stores.
- **Mitarbeit:** Ein Tippen zählt erst nach 0,3 s, denn doppelt tippen nimmt eine Meldung zurück. Die Zahl wechselt und das Handy vibriert,
  sobald der Rechner sie bestätigt.

Eigenheiten von Avalonia, die Zeit gekostet haben: Eine Rundung über der halben Höhe ergibt eine Ellipse (`Parts.Round`). Gedrückte und
gesperrte Knöpfe färbt das Thema um, darum haben sie eine eigene Vorlage (`Parts.Flat`). Eine Farbe aus `Tint` kommt beim Wechsel zwischen hell
und dunkel wieder und überschreibt, was man direkt gesetzt hat. Bei der Systemschrift nimmt es für jede Stärke und Größe die Abstände der
normalen in 28 Punkt, Überschriften stehen dann viel zu eng; `Handy.iOS/SystemFont.cs` gleicht das an Apples Ausgabe an. Mit Googles Roboto
stimmen die Abstände. Samsung und andere bringen eigene Schriften mit, das zeigt erst ein echtes Gerät.

## Was geprüft ist und was nicht

**Die App am Handy** spricht in allen Prüfungen über eine echte Verbindung mit der echten App am Rechner. Ohne Bildschirm, auf dem Mac und bei
GitHub unter Windows: jede Ansicht mit nachgestellten Berührungen, dazu Laden und Aufheben der Bilder. Im Simulator, am iPhone und am iPad,
auch so verschlankt wie fürs echte Gerät: koppeln, verlassen, nach der Rückkehr in 0,3 s wieder verbunden, Neustart ohne neues Koppeln, in
Ruhe 0,1 s Rechenzeit in 8 s. Das Fenster der Kamera geht dort auf und wieder zu, aber ohne Bild, denn der Simulator hat keine Kamera. Auf 9
absichtlich eingebaute Fehler schlugen die Prüfungen an. Auf einem echten iPhone 13 klappen seit dem 26.12.2026 QR-Code, Koppeln, WLAN und
Bluetooth mit einem Windows-PC und einem Mac, auch der Laserpointer sitzt richtig. Seit dem 28.12.2026 klappt dort auch der Wechsel zwischen
beiden ohne WLAN, in unter 1 s. Geht das WLAN aus, steht Bluetooth 1 bis 1,4 s, nachdem der Rechner es bemerkt hat. Offen sind Vibration, Drehen und Akku. Die
Schriftgröße aus den Einstellungen übernimmt sie nicht, und wie gut VoiceOver damit klappt, ist ungeprüft; beides kann die erste App besser.

**Die App für Android** lief bisher nur im Emulator, als Auslieferungsfassung unter Android 16 und Android 10, noch nie auf einem echten Handy. Geprüft
sind dort: mit der Kamera den QR-Code vom Bild lesen, einen fremden ablehnen, koppeln, blättern, Zurück-Geste, verlassen, nach der Rückkehr in 0,2 bis
0,4 s wieder verbunden, Neustart ohne neues Koppeln, in Ruhe 0,1 bis 0,2 s Rechenzeit in 8 s; dazu hell und dunkel, hoch und quer, Handy- und
Tabletgröße. Bluetooth nur unter Android 16 im simulierten Funk, mit Googles Bumble als Rechner: beide Fragen nach der Erlaubnis, koppeln, Folien und
Notizen, Wechsel ins WLAN und nach 0,4 s zurück, wenn es ausfällt, Bluetooth aus und wieder an. Offen sind echter Funk (Tempo, Reichweite, Stabilität),
Bluetooth unter Android 10 und 11, eine echte Kamera, Vibration, Akku und TalkBack. Die Knöpfe sind für Vorleseprogramme benannt, denn so findet sie
auch die Prüfung.

**Die App für Windows** läuft bei GitHub auf Windows Server mit Intel/AMD und Windows 11 mit ARM: startet, klappt über der Uhr auf, zeigt beim ersten
Zuklappen den Hinweis, bleibt beim Koppeln offen, hat keinen Knopf in der Taskleiste, braucht im Hintergrund keine messbare Rechenzeit. Auf dem Server
klickt die Prüfung dafür mit der Maus, aufs Symbol und daneben. Auf der Maschine mit ARM liegt die Ersteinrichtung von Windows über allem: Dort kommt
kein Klick an und das Fenster nie nach vorn, es muss also von selbst zuklappen. PowerPoint spielt dort ein zweites Programm, das sich wie das echte
bei Windows anmeldet und die Eigenheiten nachmacht, die am echten gemessen sind. Geprüft sind auch Laserpunkt (Ort, Farbe, Klicks gehen durch, nach 1
s weg; auch das nur auf dem Server), verschlüsselte Kopplungen und der Start beim Anmelden. Auf 15 absichtlich eingebaute Fehler schlugen die
Prüfungen an. Auch ein Update macht sie dort wie ein Benutzer, nur von einem nachgebauten GitHub: am selben Ort, Einstellungen und fremde Dateien im
Ordner unberührt, trotz Doppelklick mittendrin. Startet die neue Version nicht, läuft die alte weiter. Hält ein anderes Programm eine Datei fest,
kommen alle schon getauschten zurück, und die alte startet wieder. Auf 11 absichtlich eingebaute Fehler im Update schlugen die Prüfungen an.

**Die App für den Mac** ist dort als fertige, signierte App gelaufen, mit einem nachgebildeten Handy im WLAN und einem Skript, das PowerPoint nur
spielt: koppeln, Notizen, Bilder aus dem PDF, blättern, Laserpunkt (auch nach 1 s ohne Nachricht weg), schließen und wieder öffnen, Neustart ohne
neues Koppeln, Start wie bei der Anmeldung, beenden. Mit echten Mausklicks geprüft ist auch das Aufklappen: unter dem Symbol, am zweiten Bildschirm,
über einem Vollbild; zu mit einem Klick daneben, auf ein anderes Symbol, noch einmal aufs eigene und mit Esc, und danach hat das vorige Programm die
Tastatur wieder. Der Bildschirm bleibt während der Show an. Was das Handy sieht, prüft `pruefen-rechner.sh` mit denselben Abläufen wie für Windows.
Auf 5 absichtlich eingebaute Fehler schlugen die Prüfungen an.

Den Kern geprüft auf dem Mac, im iPhone-Simulator, im Android-Emulator und unter Windows (bei GitHub, Windows Server mit Intel/AMD und Windows 11 mit ARM):
offizielle Noise-Testdaten für beide Muster; dieselben Muster mit P-256 gegen eine zweite, unabhängige Umsetzung mit Apples CryptoKit
(`Pruefung/gegenprobe.swift`); jedes veränderte, wiederholte, verschluckte oder vertauschte Paket fällt auf; Angriffe mit abfotografiertem
Code; Störer; Funkloch; 20-mal zurück in die App; Wechsel der Wege; zwei Handys; zwei Rechner, auch nur über Bluetooth; alte und neue Version;
klemmender Funk. Auf 25 absichtlich eingebaute Fehler schlugen die Prüfungen jedes Mal an.

**Echtes iPhone gegen den Mac** (iPhone 13, WLAN vom Mac freigegeben, 25.12.2026, alle Teile von `geraet.sh` bestanden):

| | WLAN | Bluetooth |
|---|---|---|
| Laserpunkt hin und zurück | meist 5 ms, 95 % unter 12 ms, höchstens 142 ms | meist 50 ms, 95 % unter 65 ms, höchstens 91 ms |
| Zurück in die App | meist 0,11 s, höchstens 0,26 s | meist 1,5 s, höchstens 1,6 s |
| Folienbild | 300 KB in 0,06 s | 76 KB in 3,1 bis 3,4 s, der Stand überholt es (meist 114 ms) |
| Koppeln, bis die Zahl erscheint | 1,1 s | 1,5 s |

Fällt das WLAN aus, geht es nach 4,8 s über Bluetooth weiter, davon 4 s bis zum Bemerken. Zurück ins WLAN geht es ohne Lücke, von 800 Befehlen
fehlte keiner. Unter Dauerlast (Bilder und Laserpointer zugleich, 1 Minute) hielt Bluetooth, ein Bild brauchte dann aber rund 9 s und der Stand
rund 0,3 s. Die Apps sollen Bilder über Bluetooth deshalb klein halten und vorab laden.

Noch offen, weil dafür Geräte oder die fertigen Apps nötig sind:
- **Die App für den Mac im Alltag:** Mit dem echten PowerPoint fuhr sie eine Testpräsentation mit 6 Folien fehlerfrei ab (26.12.2026, das Handy
  simuliert): starten, blättern, Klicks, Schwarz, springen, über das Ende hinaus, Notizen, Bilder. Bis der neue Stand am Handy ist, vergehen
  0,15 bis 0,2 s, beim Starten der Show 0,6 bis 0,9 s. Mit einem iPhone 13 klappte sie am selben Tag über WLAN und eine Minute lang über
  Bluetooth. Offen sind lange Präsentationen, eine ganze Stunde über Bluetooth, getippte Sprünge, Referentenansicht und Beamer.
- **Frage nach den Daten anderer Apps am Mac:** Die Folienbilder liegen kurz im geschützten Ordner von PowerPoint. macOS fragt deshalb nach jedem
  Start der App einmal um Erlaubnis. Gibt PowerPoint sie stattdessen gleich in unseren Zwischenspeicher aus, fragt es selbst danach, aber nur beim
  ersten Mal und für den ganzen Ordner. Zu prüfen ist noch, ob es sich das über einen eigenen Neustart hinweg merkt.
- **Die App auf einem echten Windows-PC:** Sie startet, verbindet sich über Bluetooth mit einem iPhone 13 und erkennt eine Präsentation im
  echten PowerPoint, auch über WLAN und mit 13 Folien (26.12.2026). Per Knopf hat sie sich dort von 0.2.0 auf 0.3.0 aktualisiert, aus der echten
  Veröffentlichung (28.12.2026): rund 1 s ohne App, Einstellungen, Kopplung und Autostart wie vorher. Offen sind Beamer und Referentenansicht. Smart App Control beurteilt
  jede Datei ohne Signatur und jeden Bau einzeln: Mal blockierte es `Avalonia.Themes.Fluent2.dll`, mal `Folienheld.Rechner.dll`, und die App
  endete ohne Meldung. Auf PCs mit dieser Sperre startet sie verlässlich erst mit Signatur.
- **PowerPoint schließen, während die App läuft:** Sie hängt sich mehrmals je Sekunde kurz an. Dass es danach wirklich endet, ist nur mit der
  Nachbildung geprüft. Auch `BuiltInDocumentProperties` während der Show ist am echten noch nicht gemessen. Beides geht mit einem Skript,
  sobald der Windows-Laptop wieder da ist.
- **Bluetooth unter Windows:** Koppeln, Verlassen der App und Zurückkommen klappen am echten PC. Verzögerung, Folienbilder und Dauerlast sind
  mit der App noch nicht gemessen. Bei GitHub zeigt sich nur, dass sie ohne Bluetooth nicht stolpert.
- **Android auf einem echten Handy:** siehe oben. Die App läuft nur auf Geräten mit 64 Bit. Sehr billige haben manchmal ein Android mit 32 Bit, dafür
  müsste sie `android-arm` mitbringen.
- **Andere Netze:** Gemessen ist nur das WLAN, das dieser Mac selbst freigibt. Schul-WLAN, Router und Hotspot des Handys fehlen.
- **Akku:** Was der Takt des Rechners das Handy kostet, ist nicht gemessen.
- Eine Prüfung durch Fachleute hat die Verschlüsselung nicht hinter sich.

## Für die Apps vormerken

Bluetooth:
- Die Kennungen stehen in `Packets`. Es sind andere als im Prototyp, sonst antworteten auch alte Proben.
- Zwei Geräte haben nur eine Funkverbindung miteinander. Am Rechner muss `Open` deshalb scheitern, solange zu diesem Handy schon eine Leitung
  offen ist. Endet `Pump`, trennt der Rechner.
- Ein iPhone kann nicht trennen. Meldet sich ein Rechner neu an, bekommt er neue `Packets`.
- Ob sich das Handy bemerkbar machen soll, sagt `Phone.Findable`, bei jedem `Changed` neu.
- Apple: Alles auf einer Warteschlange aufrufen, auch das Senden. Von anderen Threads aus meldete macOS unter Last nach 20 bis 40 s nicht
  mehr, dass der Funk wieder etwas annimmt. Und der Mac findet auch iPhones, deren App schläft. Die muss er übergehen, siehe `ComputerRadio`.
- Android: Es darf immer nur eine Nachricht unterwegs sein, die nächste erst nach `OnNotificationSent`, sonst geht sie verloren. Und länger als 512 Byte
  darf keine sein, auch wenn die Verbindung mehr fasst; das begrenzt `Packets` für alle.
- Windows: Bluetooth auf einem Hintergrund-Thread (MTA) anlegen und benutzen, auf dem Oberflächen-Thread kommen Nachrichten oft nicht an.
  Das Geräte-Objekt offen halten, sonst dauert die Rückkehr 3–4 s statt 1 s. Beides gemessen, siehe Prototyp.
- Windows: Nach jeder Leitung die Ereignisse (`ValueChanged`, `ConnectionStatusChanged`) abmelden und alles freigeben, sonst halten sich
  Windows und die App gegenseitig fest. Am 27.12.2026 lagen so nach gut zwei Stunden über 760 alte Leitungen herum. Als das Handy trennte,
  fragten sie alle zugleich den Bluetooth-Dienst, und der antwortete niemandem mehr. Weil so ein Aufruf nie zurückkommt, wartet `Search` auf
  Bluetooth höchstens 2 s; im WLAN verbindet sich der Rechner auch dann.

Handy:
- `Stop()` erst im Hintergrund aufrufen, nicht schon, wenn ein Systemdialog die App verdeckt. Es bricht sonst eine laufende Kopplung ab.
- Android: Die Bonjour-Anmeldung übergibt die App in `Phone.Announce`, bevor `Phone` startet. Selbst kann es das nur auf Apple-Geräten.
- Android: Die neue Brücke von Java zu C# (`AndroidEnableMarshalMethods`) ist abgeschaltet. Mit ihr stürzte die Auslieferungsfassung unter Android 10
  beim Start ab, die zum Testen aber nicht. Deshalb immer die Auslieferungsfassung prüfen.
- Android: Zielt die App einmal auf Android 17 (API 37), braucht sie für das WLAN die Erlaubnis
  [`ACCESS_LOCAL_NETWORK`](https://developer.android.com/privacy-and-security/local-network-permission). Bis dahin ist sie stillschweigend erteilt.
- Android: Jeder Rechner signiert die App bisher mit einem eigenen Schlüssel zum Testen, und ein Update lässt sich nur mit demselben installieren. Vor
  der Weitergabe braucht sie einen festen, der gut gesichert ist: Geht er verloren, gibt es keine Updates mehr.

Mac:
- Gebaut ist die App nur für Macs mit Apple-Chip. Installiert hat sie 152 MB, das DMG gut 40.
- `DS_Store` für das DMG gilt nur für genau den Namen „Folienheld.app“. Die Kennung `at.folienheld.pruefung.mac` stammt noch aus der Zeit als Testapp und
  bleibt, sie sieht niemand.

Microsoft Store (kostenlos, Microsoft signiert selbst, aber nur ein MSIX-Paket; das gibt es noch nicht):
- Was eine App dort in die Registrierung schreibt, [bleibt ihr privat](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-prepare).
  Der Start beim Anmelden wirkte dann nicht, obwohl das Häkchen sitzt. Er braucht eine
  [startupTask](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop-startuptask) im Paket.
- Dasselbe gilt womöglich für den Ordner mit den Klassen. Beim Deinstallieren wären sie dann weg, davor muss die App warnen.

Rechner:
- `System.Threading.ThreadPool.UnfairSemaphoreSpinLimit` auf 0 setzen: Mit Laserpointer kostete der Kern auf dem Mac so 6 statt 11 % eines
  Rechenkerns, für beide Seiten zusammen. Die Suche im Leerlauf kostet 1,4 %.
