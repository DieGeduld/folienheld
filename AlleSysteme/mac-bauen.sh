#!/bin/zsh
# Baut und signiert die App für den Mac: ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld.app. Zum Starten doppelklicken oder `open`.
# Zum Weitergeben packt sie danach mac-paket.sh. SIGNATUR=- signiert ohne Zertifikat, so macht es GitHub. Angaben gehen an .NET, etwa -p:Version=99.0.0.
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=${DOTNET_ROOT:-~/Library/Developer/Folienheld/dotnet} DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
app=ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld.app
rm -f ausgabe/mac/obj/Rechner.Mac/*/AppManifest.plist(N)   # sonst übersieht das SDK Änderungen an Info.plist
$DOTNET_ROOT/dotnet build Rechner.Mac -c Release -v q -p:EnableCodeSigning=false --artifacts-path ausgabe/mac $@ > ausgabe/mac.txt 2>&1 || { grep -hE 'error|warning' ausgabe/mac.txt | sort -u; exit 1 }
# Immer mit der Developer ID, auch zum Ausprobieren: An ihr erkennt macOS die App wieder und vergisst die Erlaubnisse sonst bei jedem Wechsel.
# Gehärtet („runtime“) verlangt es Apple zum Weitergeben. Ohne Zertifikat geht das nicht, dann dürfte die App ihre eigenen Teile nicht laden.
wer=${SIGNATUR:-Developer ID Application}; [[ $wer = - ]] && wie=(--timestamp=none) || wie=(--timestamp --options runtime)
# Erst die enthaltenen Teile, dann das Ganze
{ codesign --force $wie -s $wer $app/Contents/MonoBundle/*.dylib && codesign --force $wie --entitlements Rechner.Mac/Rechte.plist -s $wer $app } 2> ausgabe/signatur.txt || { cat ausgabe/signatur.txt; exit 1 }
touch $app   # Der Bau lässt dem Ordner sein altes Datum. Wer die App dann aus dem DMG ersetzt, sähe weiter das Symbol der alten.
codesign --verify --deep --strict $app && echo "✓ $PWD/$app"
