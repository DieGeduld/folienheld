#!/bin/zsh
# Prüft die Verbindung zwischen diesem Mac und einem echten iPhone. Aufruf: ./geraet.sh "iPhone 13" Schritt …
#   bauen         baut und signiert die Testapps für iPhone und Mac. Das Apple-Profil gilt ein Jahr, danach holt es ein neues.
#                 Ein weiteres iPhone vorher im Apple-Konto eintragen, sonst fehlt es im Profil.
#   installieren  bringt die Testapp auf das iPhone, entfernen löscht sie dort wieder.
#   Kern          dieselben Prüfungen wie ./pruefen.sh, auf dem iPhone selbst
#   WlanPairing WlanTraffic WlanReturn RadioPairing RadioTraffic RadioLoad RadioReturn RealSwitch: iPhone gegen Mac, je rund 1 Minute
#   app           baut und signiert die App fürs Handy, installieren-app bringt sie auf das iPhone. Dort heißt sie „Folienheld-Test“ und ersetzt die
#                 Testapp. Die aus TestFlight hat eine andere Kennung und bleibt daneben.
# Vorher das iPhone anschließen und entsperren, für Radio… und RealSwitch am Mac Bluetooth einschalten. Beim ersten Mal fragen beide
# Geräte, ob Folienheld-Test Bluetooth und das lokale Netz benutzen darf.
cd "${0:A:h}"; mkdir -p ausgabe
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
modell=${1:?Aufruf: ./geraet.sh \"iPhone 13\" Schritt …}; shift
id=at.folienheld.pruefung
handyapp=ausgabe/iphone/bin/Pruefung.iOS/release_ios-arm64/PruefungSimulator.app
neueapp=ausgabe/iphone/bin/Handy.iOS/release_ios-arm64/FolienheldHandy.app
macapp=ausgabe/mac/bin/Pruefung.Mac/release_osx-arm64/Folienheld-Test.app
spender=ausgabe/profil/Build/Products/Debug-iphoneos/Folienheld.app

profil() {
  # Ein Profil legt Xcode nur beim Bauen eines Xcode-Projekts an. Dafür dient die erste App unter fremder Kennung, installiert wird sie nicht.
  if ! security cms -D -i $spender/embedded.mobileprovision 2>/dev/null | python3 -c 'import sys,plistlib,datetime as d; sys.exit(plistlib.load(sys.stdin.buffer)["ExpirationDate"] < d.datetime.now()+d.timedelta(hours=12))' 2>/dev/null; then
    rm -f $spender/embedded.mobileprovision
    xcodebuild -project ../Folienheld.xcodeproj -scheme Folienheld -configuration Debug -destination generic/platform=iOS -derivedDataPath ausgabe/profil \
      -allowProvisioningUpdates PRODUCT_BUNDLE_IDENTIFIER=$id build > ausgabe/profil.txt 2>&1 || { echo "✗ Profil"; grep -E 'error:' ausgabe/profil.txt | sort -u | head -5; exit 1 }
  fi
}

signieren() { codesign --force --timestamp=none -s "${wer:-Apple Development}" "$@" 2> ausgabe/signatur.txt || { echo "✗ Signatur"; cat ausgabe/signatur.txt; exit 1 } }

einpacken() {   # Profil und Signatur für eine App fürs iPhone
  cp $spender/embedded.mobileprovision $1/
  codesign -d --entitlements ausgabe/rechte.plist --xml $spender 2>/dev/null
  for f in $1/Frameworks/*(N) $1/*.dylib(N); do signieren $f; done   # erst die enthaltenen Teile, dann das Ganze
  signieren --entitlements ausgabe/rechte.plist $1
  codesign --verify --deep --strict $1
}

app() {
  profil
  rm -f ausgabe/iphone/obj/Handy.iOS/*/AppManifest.plist(N)   # sonst übersieht das iOS-SDK Änderungen an Info.plist
  $DOTNET_ROOT/dotnet build Handy.iOS -c Release -r ios-arm64 -p:EnableCodeSigning=false -p:ApplicationId=$id -p:ApplicationTitle=Folienheld-Test --artifacts-path ausgabe/iphone > ausgabe/handy-iphone.txt 2>&1 || { grep -hE 'error' ausgabe/handy-iphone.txt | sort -u; exit 1 }
  einpacken $neueapp && echo "✓ gebaut und signiert, gültig bis $(security cms -D -i $neueapp/embedded.mobileprovision 2>/dev/null | plutil -extract ExpirationDate raw -)"
}

bauen() {
  profil
  $DOTNET_ROOT/dotnet build Pruefung.iOS -c Release -r ios-arm64 -p:EnableCodeSigning=false --artifacts-path ausgabe/iphone > ausgabe/iphone.txt 2>&1 &
  $DOTNET_ROOT/dotnet build Pruefung.Mac -c Release -p:EnableCodeSigning=false --artifacts-path ausgabe/mac > ausgabe/mac.txt 2>&1 || { grep -hE 'error' ausgabe/mac.txt | sort -u; exit 1 }
  wait $! || { grep -hE 'error' ausgabe/iphone.txt | sort -u; exit 1 }
  einpacken $handyapp || exit 1
  wer="Developer ID Application"   # wie die App am Rechner, die dieselbe Kennung hat. Sonst vergisst macOS die Erlaubnisse beider bei jedem Wechsel.
  for f in $macapp/Contents/MonoBundle/*.dylib; do signieren $f; done
  signieren $macapp
  codesign --verify --deep --strict $macapp && echo "✓ gebaut und signiert"
}

finden() {
  xcrun devicectl list devices --json-output ausgabe/geraete.json > /dev/null 2>&1
  geraet=$(python3 -c '
import json,sys
for d in json.load(open("ausgabe/geraete.json"))["result"]["devices"]:
    h = d["hardwareProperties"]
    if h.get("reality") == "physical" and h.get("marketingName") == sys.argv[1] and d["connectionProperties"].get("tunnelState") != "unavailable": print(h["udid"])' $modell)
  [[ -n $geraet && $geraet != *$'\n'* ]] || { echo "✗ $modell nicht erreichbar. Bitte anschließen und entsperren."; exit 1 }
}

for schritt in $@; do
  case $schritt in
    bauen) bauen ;;
    app) app ;;
    installieren|installieren-app) finden; xcrun devicectl device install app --device $geraet $([[ $schritt == *-app ]] && echo $neueapp || echo $handyapp) > ausgabe/installieren.txt 2>&1 && echo "✓ installiert" || { tail -5 ausgabe/installieren.txt; exit 1 } ;;
    entfernen) finden; xcrun devicectl device uninstall app --device $geraet $id > /dev/null && echo "✓ entfernt" ;;
    Kern) finden; xcrun devicectl device process launch --console --terminate-existing --device $geraet $id 2>&1 | tee ausgabe/kern-iphone.txt ;;
    *) finden; rm -f ausgabe/geraet-$schritt.txt; touch ausgabe/geraet-$schritt.txt
       # Mit `open`, sonst hielte macOS das Terminal für die App, die Bluetooth will.
       open -n -W --stdout $PWD/ausgabe/geraet-$schritt.txt --stderr $PWD/ausgabe/geraet-fehler.txt $macapp --args $geraet $PWD/ausgabe/kopplung-mac.json $schritt; cat ausgabe/geraet-$schritt.txt ;;
  esac
done
