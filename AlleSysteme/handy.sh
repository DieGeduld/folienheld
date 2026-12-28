#!/bin/zsh
# Die App fürs Handy im iPhone-Simulator, gegen die App am Rechner mit nachgebautem PowerPoint (rund 1 Minute, Bilder davon in ausgabe/bilder-simulator).
# Aufs echte iPhone kommt sie mit ./geraet.sh "iPhone 13" app
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
geraet=${1:-iPhone 17e}
xcrun simctl boot "$geraet" 2>/dev/null; xcrun simctl bootstatus "$geraet" > /dev/null &
rm -f ausgabe/simulator/obj/Handy.iOS/*/AppManifest.plist(N)   # sonst übersieht das iOS-SDK Änderungen an Info.plist
$DOTNET_ROOT/dotnet build Handy.iOS -c Debug -r iossimulator-arm64 -p:EnableCodeSigning=false --artifacts-path ausgabe/simulator > ausgabe/handy-simulator.txt 2>&1 &
handy=$!
$DOTNET_ROOT/dotnet build Pruefung.Rechner -c Release -v q --artifacts-path ausgabe > ausgabe/bau-rechner.txt 2>&1 || { grep -E 'error|warning' ausgabe/bau-rechner.txt | sort -u; exit 1 }
wait $handy || { grep -E 'error|warning' ausgabe/handy-simulator.txt | sort -u; exit 1 }
# Selbst signieren, siehe simulator.sh
app=ausgabe/simulator/bin/Handy.iOS/debug_iossimulator-arm64/FolienheldHandy.app
for f in $app/*.dylib $app; do codesign --force --deep --timestamp=none -s - $f 2>/dev/null; codesign --verify $f || exit 1; done
wait
xcrun simctl status_bar "$geraet" override --time 09:41 --batteryState charged --batteryLevel 100
xcrun simctl uninstall "$geraet" at.folienheld.pruefung; xcrun simctl install "$geraet" $app || exit 1
pruefung=ausgabe/bin/Pruefung.Rechner/release
$DOTNET_ROOT/dotnet $pruefung/PruefungRechner.dll --simulator "$geraet"; ergebnis=$?
xcrun simctl status_bar "$geraet" clear
rm -rf ausgabe/bilder-simulator; mkdir -p ausgabe/bilder-simulator; mv $pruefung/bilder/s*.png ausgabe/bilder-simulator/
exit $ergebnis
