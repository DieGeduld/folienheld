#!/bin/zsh
# Bringt die Probe auf das angeschlossene, entsperrte iPhone. Das kostenlose Apple-Profil gilt nur 7 Tage;
# jeder Aufruf holt ein frisches. Ohne iPhone ausprobieren: ./iphone.sh nur-signieren
cd "${0:A:h}"
id=at.folienheld.probe
app=ausgabe/bau-iphone/bin/Probe.iOS/release_ios-arm64/FolienheldProbe.app
spender=ausgabe/profil/Build/Products/Debug-iphoneos/Folienheld.app
mkdir -p ausgabe/alte-profile
rm -f $spender/embedded.mobileprovision   # sonst fiele ein gescheiterter Abruf nicht auf

# Eigene alte Profile beiseitelegen, sonst verwendet Xcode sie bis zum Ablauf weiter. Fremde bleiben, wo sie sind.
for f in ~/Library/Developer/Xcode/UserData/Provisioning\ Profiles/*.mobileprovision(N); do
  [[ $(security cms -D -i $f 2>/dev/null | plutil -extract Entitlements.application-identifier raw - 2>/dev/null) == *.$id ]] && mv $f ausgabe/alte-profile/
done

# Xcode legt das Profil nur beim Bauen eines Xcode-Projekts an. Dafür dient die jetzige App unter fremder Kennung;
# von ihr werden nur Profil und Rechte übernommen, installiert wird sie nicht.
(xcodebuild -project ../../Folienheld.xcodeproj -scheme Folienheld -configuration Debug -destination generic/platform=iOS \
  -derivedDataPath ausgabe/profil -allowProvisioningUpdates PRODUCT_BUNDLE_IDENTIFIER=$id build > ausgabe/profil.txt 2>&1 \
  && echo "✓ Profil" || { echo "✗ Profil"; grep -E 'error:' ausgabe/profil.txt | sort -u | head -5 }) &
./bauen.sh iphone & wait
[[ -f $spender/embedded.mobileprovision && -d $app ]] || exit 1

cp $spender/embedded.mobileprovision $app/
codesign -d --entitlements ausgabe/rechte.plist --xml $spender 2>/dev/null
signieren() { codesign --force --timestamp=none -s "Apple Development" "$@" || { echo "✗ Signatur"; exit 1 } }
for f in $app/Frameworks/*(N) $app/*.dylib(N); do signieren $f; done   # erst die enthaltenen Teile, dann das Ganze
signieren --entitlements ausgabe/rechte.plist $app
codesign --verify --deep --strict $app || { echo "✗ Signatur"; exit 1 }
echo "✓ signiert, gültig bis $(security cms -D -i $app/embedded.mobileprovision 2>/dev/null | plutil -extract ExpirationDate raw -)"
[[ $1 == nur-signieren ]] && exit 0

xcrun devicectl list devices --json-output ausgabe/geraete.json > /dev/null 2>&1
geraet=$(python3 -c '
import json
for d in json.load(open("ausgabe/geraete.json"))["result"]["devices"]:
    if d["hardwareProperties"].get("reality") == "physical" and d["connectionProperties"].get("tunnelState") != "unavailable": print(d["hardwareProperties"]["udid"]); break')
[[ -n $geraet ]] || { echo "✗ Kein iPhone gefunden. Bitte anschließen und entsperren."; exit 1 }
xcrun devicectl device install app --device $geraet $app > /dev/null && echo "✓ installiert" || exit 1
xcrun devicectl device process launch --terminate-existing --device $geraet $id > /dev/null && echo "✓ gestartet" || echo "✗ Start: Ist das iPhone entsperrt?"
