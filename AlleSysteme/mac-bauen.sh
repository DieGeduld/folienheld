#!/bin/zsh
# Baut und signiert die App für den Mac: ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld-Test.app. Zum Starten doppelklicken oder `open`.
# SIGNATUR=- signiert ohne Zertifikat, so macht es GitHub.
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=${DOTNET_ROOT:-~/Library/Developer/Folienheld/dotnet} DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
app=ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld-Test.app
rm -f ausgabe/mac/obj/Rechner.Mac/*/AppManifest.plist(N)   # sonst übersieht das SDK Änderungen an Info.plist
$DOTNET_ROOT/dotnet build Rechner.Mac -c Release -v q -p:EnableCodeSigning=false --artifacts-path ausgabe/mac > ausgabe/mac.txt 2>&1 || { grep -hE 'error|warning' ausgabe/mac.txt | sort -u; exit 1 }
# Nicht nur für diesen Mac signiert, sonst vergisst er die Erlaubnisse nach jedem Bauen. Erst die enthaltenen Teile, dann das Ganze.
for f in $app/Contents/MonoBundle/*.dylib $app; do codesign --force --timestamp=none -s "${SIGNATUR:-Apple Development}" $f 2> ausgabe/signatur.txt || { cat ausgabe/signatur.txt; exit 1 }; done
codesign --verify --deep --strict $app && echo "✓ $PWD/$app"
