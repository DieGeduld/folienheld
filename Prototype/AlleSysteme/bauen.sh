#!/bin/zsh
# Baut den Prototyp nach ausgabe/. Ohne Angabe alles, sonst: mac, windows, simulator, iphone (unsigniert)
# ./bauen.sh fernzugriff legt den Ordner an, der einen Windows-PC für Tests vom Mac aus öffnet.
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
dn() { local n=$1; shift
  rm -f ausgabe/bau-$n/obj/Probe.iOS/*/AppManifest.plist(N)   # sonst übersieht das iOS-SDK Änderungen an Info.plist
  $DOTNET_ROOT/dotnet "$@" --artifacts-path ausgabe/bau-$n > ausgabe/bau-$n.txt 2>&1 && echo "✓ $n" || { echo "✗ $n"; grep -E 'error' ausgabe/bau-$n.txt | sort -u | head -5; return 1; } }

mac() {
  dn mac-app publish Probe.Desktop -c Release -r osx-arm64 --self-contained || return
  local app=ausgabe/Folienheld-Probe.app
  rm -rf $app; mkdir -p $app/Contents/MacOS
  cp -R ausgabe/bau-mac-app/publish/Probe.Desktop/release_osx-arm64/ $app/Contents/MacOS/
  rm -f $app/Contents/MacOS/*.pdb
  cp Probe.Desktop/Info.plist $app/Contents/
  codesign --force --deep --timestamp=none -s "${SIGNATUR:-Apple Development}" $app 2>/dev/null && codesign --verify --deep $app && echo "✓ $app"
}
windows() {
  dn windows publish Probe.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true || return
  cp ausgabe/bau-windows/publish/Probe.Desktop/release_win-x64/Folienheld-Probe.exe ausgabe/ && echo "✓ ausgabe/Folienheld-Probe.exe"
}
simulator() {
  dn simulator build Probe.iOS -c Debug -r iossimulator-arm64 -p:EnableCodeSigning=false || return
  # Selbst signieren: Der eingebaute Schritt scheitert an einer Datei von Microsoft, deren alte Signatur widersprüchliche Zeiten nennt
  # (codesign signiert sie, meldet aber einen Fehler). Bibliotheken im App-Ordner einzeln, denn --deep übergeht sie.
  local app=ausgabe/bau-simulator/bin/Probe.iOS/debug_iossimulator-arm64/FolienheldProbe.app
  for f in $app/*.dylib $app; do
    codesign --force --deep --timestamp=none -s - $f 2>/dev/null
    codesign --verify $f || echo "✗ Signatur $f"
  done
}
iphone() { dn iphone build Probe.iOS -c Release -r ios-arm64 -p:EnableCodeSigning=false }
fernzugriff() {
  local key=~/Library/Developer/Folienheld/windows-schluessel   # nur für diese Tests, liegt nie im Repo
  [[ -f $key ]] || ssh-keygen -q -t ed25519 -N '' -C folienheld-tests -f $key || return
  rm -rf ausgabe/Fernzugriff; cp -R Fernzugriff ausgabe/ && cp $key.pub ausgabe/Fernzugriff/mac-schluessel.pub && echo "✓ ausgabe/Fernzugriff"
}

for ziel in ${@:-mac windows simulator iphone}; do $ziel & done; wait
