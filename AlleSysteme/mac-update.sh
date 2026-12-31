#!/bin/zsh
# Prüft am Mac ein echtes Update, so wie start.ps1 unter Windows: Die App findet eine neue Version, tauscht sich aus und startet neu. Dabei bekommen
# sie und ihr Ordner den neuen Namen, bis 0.4.0 hießen beide „Folienheld-Test“. Danach drei, die nicht taugen. Knapp 2 Minuten, davon eine zum Bauen;
# mit „schnell“ dahinter gilt, was vom letzten Mal noch da ist. Alles liegt in ausgabe/update.noindex, so zeigt Spotlight die Kopien nicht. Die
# installierte App und ihre Daten bleiben unberührt.
# Das Terminal braucht die Erlaubnis für die Bedienungshilfen, denn es drückt die Knöpfe.
cd "${0:A:h}"
hier=$PWD/ausgabe/update.noindex alte=$hier/Programme/Folienheld-Test.app neu=$hier/neu/Folienheld.app web=$hier/web
daten="$hier/heim/Library/Application Support/Folienheld"
if [[ $1 != schnell ]]; then
  rm -rf $hier; mkdir -p $hier
  gebaut=ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld.app
  ./mac-bauen.sh -p:Version=99.0.0 && ditto $gebaut $hier/99.app && ./mac-bauen.sh && ditto $gebaut $hier/jetzt.app || exit 1
  cat > $hier/fenster.swift <<'SWIFT'
import AppKit
// fenster <pid>: alles, was die App gerade zeigt. fenster <pid> <Name>: drückt diesen Knopf, bei „Symbol“ das in der Menüleiste.
let a = CommandLine.arguments, app = AXUIElementCreateApplication(pid_t(a[1])!)
func get(_ e: AXUIElement, _ name: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, name as CFString, &v) == .success ? v : nil }
func press(_ e: AXUIElement) { AXUIElementPerformAction(e, kAXPressAction as CFString); exit(0) }
if a.last == "Symbol", let bar = get(app, "AXExtrasMenuBar"), let icons = get(bar as! AXUIElement, kAXChildrenAttribute) as? [AXUIElement] { icons.forEach(press) }
func walk(_ e: AXUIElement) {
    let texts = [kAXTitleAttribute, kAXValueAttribute, kAXDescriptionAttribute].compactMap { get(e, $0) as? String }.filter { !$0.isEmpty }
    if a.count == 2 { texts.forEach { print($0) } } else if texts.contains(a[2]), get(e, kAXRoleAttribute) as? String == kAXButtonRole { press(e) }
    for child in get(e, kAXChildrenAttribute) as? [AXUIElement] ?? [] { walk(child) }
}
for window in get(app, kAXWindowsAttribute) as? [AXUIElement] ?? [] { walk(window) }
exit(a.count == 2 ? 0 : 1)
SWIFT
  swiftc $hier/fenster.swift -o $hier/fenster || exit 1
fi
rm -rf $hier/{Programme,heim,web}; mkdir -p $hier/Programme $daten{,-Test} $web/latest/download; ditto $hier/jetzt.app $alte
print '{"plans":[],"log":{}}' > $daten/klassen.json; print '{"knowsTray":true}' > $daten-Test/einstellungen.json   # das eine von der ersten Mac-App, das andere bis 0.4.0

fehler=0
pruefe() { if [[ $2 == ja ]]; then echo "✓ $1${3:+ ($3)}"; else echo "✗ $1${3:+ ($3)}"; ((fehler++)); fi }
wahr() { $@ > /dev/null 2>&1 && echo ja }
laeuft() { pgrep -f "$hier/Programme/[^/]*/Contents/MacOS" }
warte() { local i; for i in {1..${zeit:-60}}; do eval $1 && return; sleep 0.25; done; return 1 }   # höchstens 15 s, sonst `zeit` Viertelsekunden
sagt() { $hier/fenster $(laeuft) 2> /dev/null | grep -qF -- $1 }
# Klappt das Fenster auf, falls es zu ist, und verlässt den QR-Code: Ohne Handy steht der immer zuerst da.
zeigen() { sagt Abbrechen && $hier/fenster $(laeuft) Abbrechen; sagt Beenden || { $hier/fenster $(laeuft) Symbol; sleep 0.7; $hier/fenster $(laeuft) Abbrechen; sleep 0.3 } }
druecken() { zeigen; $hier/fenster $(laeuft) $1 }
stand() { (cd $alte && find . -type f -exec shasum {} + | sort | shasum) }
veroeffentliche() {
  mkdir -p $web/download/v$1; ditto -c -k --norsrc --keepParent $neu $web/download/v$1/Folienheld-Mac.zip
  print "$1\nfür Windows\n$(shasum -a 256 $web/download/v$1/Folienheld-Mac.zip | cut -d' ' -f1)" > $web/latest/download/version.txt
}
suche() { warte "druecken 'Nach Updates suchen'"; warte "zeigen; sagt 'Version $1 ist da.'"; pruefe "Version $1 gefunden" $(wahr sagt "Version $1 ist da.") }
signiere() { codesign --force --timestamp=none --options runtime --entitlements Rechner.Mac/Rechte.plist -s "Developer ID Application" $1 2> /dev/null }

python3 -m http.server 47890 --bind 127.0.0.1 --directory $web > /dev/null 2>&1 & server=$!
trap 'kill $server $(laeuft) 2> /dev/null' EXIT
rm -rf $hier/neu; ditto $hier/99.app $neu; veroeffentliche 99.0.0
open -n -g --env HOME=$hier/heim --env FOLIENHELD_UPDATES=http://127.0.0.1:47890/ $alte; warte 'sagt Abbrechen'
suche 99.0.0; vorher=$(laeuft); druecken "Jetzt aktualisieren"
zeit=240 warte '[[ -n $(laeuft) && $(laeuft) != $vorher ]]' && warte 'sagt Abbrechen'
alte=$hier/Programme/Folienheld.app
pruefe "die neue läuft allein und unter dem neuen Namen" $([[ $(laeuft | wc -l) -eq 1 && $(laeuft) != $vorher && $(ps -o comm= -p $(laeuft)) == $alte/* ]] && echo ja) "$(head -1 $daten/protokoll.txt | cut -d' ' -f2-)"
pruefe "Klassen und Einstellungen liegen im neuen Ordner" $([[ ! -e $daten-Test && $(<$daten/klassen.json) == '{"plans":[],"log":{}}' && $(<$daten/einstellungen.json) == *true* ]] && echo ja)
pruefe "sie nennt die neue Nummer" $(wahr grep -q 'Folienheld 99.0.0,' $daten/protokoll.txt)
pruefe "jede Datei ist die neue, die Signatur stimmt" $(diff -r $neu $alte > /dev/null && wahr codesign --verify --deep --strict $alte)
pruefe "macOS liest das Symbol neu ein: Der Ordner der App ist von jetzt" $([[ $alte -nt $web/latest/download/version.txt ]] && echo ja)
pruefe "nichts bleibt liegen" $(warte '[[ $(ls -A $hier/Programme) == Folienheld.app && ! -e $daten/update ]]' && echo ja)

jetzt=$(stand)
print ' ' >> $neu/Contents/Resources/powerpoint.scpt; veroeffentliche 100.0.0
suche 100.0.0; vorher=$(laeuft); druecken "Jetzt aktualisieren"; warte 'zeigen; sagt "Das hat nicht geklappt."'
pruefe "nachträglich verändert: die alte läuft weiter und sagt es" $([[ $(laeuft) == $vorher ]] && wahr sagt "Das hat nicht geklappt.")

rm $neu/Contents/MonoBundle/System.Runtime.dll; signiere $neu; veroeffentliche 101.0.0
suche 101.0.0; druecken "Jetzt aktualisieren"; warte 'zeigen; sagt "startet auf diesem Rechner nicht."'
pruefe "startet nicht: die alte läuft weiter und sagt es" $([[ $(laeuft) == $vorher ]] && wahr sagt "Es bleibt bei 99.0.0.")

rm -rf $neu; ditto $hier/99.app $neu; plutil -replace LSMinimumSystemVersion -string 99.0 $neu/Contents/Info.plist; signiere $neu; veroeffentliche 102.0.0
suche 102.0.0; druecken "Jetzt aktualisieren"; zeit=240 warte '[[ -n $(laeuft) && $(laeuft) != $vorher ]]'; warte 'zeigen; sagt "Das Update hat nicht geklappt."'
pruefe "macOS öffnet sie nicht: die alte ist wieder da und sagt es" $(wahr sagt "Das Update hat nicht geklappt. Es bleibt bei 99.0.0.")
pruefe "nach allen dreien keine Datei verändert" $([[ $(stand) == $jetzt && $(ls -A $hier/Programme) == Folienheld.app ]] && echo ja)
pruefe "kein Absturz im Protokoll" $([[ -z $(grep -E 'Abgestürzt|Fehler (in der App|im Fenster)' $daten/protokoll.txt) ]] && echo ja)
exit $fehler
