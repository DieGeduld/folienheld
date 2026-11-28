#!/bin/zsh
# Baut die Mac-App mit Developer ID, lässt sie von Apple notarisieren und packt sie als ZIP für GitHub Releases.
# Voraussetzungen (einmalig):
#   1. Apple Developer Program, in Xcode → Settings → Accounts das Team, "Developer ID Application"-Zertifikat anlegen.
#   2. Zugang für notarytool im Schlüsselbund speichern (App-spezifisches Passwort von appleid.apple.com):
#        xcrun notarytool store-credentials folienheld --apple-id <apple-id> --team-id <team-id>
# Aufruf: Scripts/release-mac.sh
set -euo pipefail
cd "${0:A:h}/.."
OUT=build/release
rm -rf $OUT && mkdir -p $OUT

xcodebuild -project Folienheld.xcodeproj -scheme FolienheldMac -configuration Release \
  -archivePath $OUT/Folienheld.xcarchive -allowProvisioningUpdates archive -quiet
xcodebuild -exportArchive -archivePath $OUT/Folienheld.xcarchive \
  -exportOptionsPlist Scripts/ExportOptions-DeveloperID.plist -exportPath $OUT -allowProvisioningUpdates -quiet

VERSION=$(defaults read "$PWD/$OUT/Folienheld.app/Contents/Info.plist" CFBundleShortVersionString)
ZIP=$OUT/Folienheld-$VERSION.zip
ditto -c -k --keepParent $OUT/Folienheld.app $ZIP
xcrun notarytool submit $ZIP --keychain-profile folienheld --wait
xcrun stapler staple $OUT/Folienheld.app
rm $ZIP && ditto -c -k --keepParent $OUT/Folienheld.app $ZIP   # neu packen, jetzt mit Notarisierungs-Ticket
spctl -a -vv $OUT/Folienheld.app   # muss "accepted, source=Notarized Developer ID" melden
echo "Fertig: $ZIP"
