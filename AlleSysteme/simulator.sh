#!/bin/zsh
# Dieselben Prüfungen im iPhone-Simulator (rund 1 Minute). Nicht gleichzeitig mit pruefen.sh: Beide nutzen dieselben Anschlüsse.
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
geraet=${1:-iPhone 17e}
xcrun simctl boot "$geraet" 2>/dev/null; xcrun simctl bootstatus "$geraet" > /dev/null &
$DOTNET_ROOT/dotnet build Pruefung.iOS -c Debug -r iossimulator-arm64 -p:EnableCodeSigning=false --artifacts-path ausgabe/simulator > ausgabe/simulator.txt 2>&1 \
  || { grep -E 'error|warning' ausgabe/simulator.txt | sort -u; exit 1 }
# Selbst signieren: Der eingebaute Schritt scheitert an einer Datei von Microsoft, deren alte Signatur widersprüchliche Zeiten nennt.
app=ausgabe/simulator/bin/Pruefung.iOS/debug_iossimulator-arm64/PruefungSimulator.app
for f in $app/*.dylib $app; do codesign --force --deep --timestamp=none -s - $f 2>/dev/null; codesign --verify $f || exit 1; done
wait
xcrun simctl install "$geraet" $app && xcrun simctl launch --console-pty "$geraet" at.folienheld.pruefung | tr -d '\r' | grep -v 'connecting to IDE' | tee ausgabe/lauf-simulator.txt
xcrun simctl uninstall "$geraet" at.folienheld.pruefung
grep -q 'Alles in Ordnung' ausgabe/lauf-simulator.txt
