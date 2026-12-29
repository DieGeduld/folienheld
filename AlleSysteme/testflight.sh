#!/bin/zsh
# Die App fürs iPhone für TestFlight: ./testflight.sh baut und signiert sie, ./testflight.sh hochladen schickt genau diesen Bau danach zu Apple.
# Sie hat eine eigene Kennung, damit die Testbauten aus geraet.sh sie auf dem iPhone nicht überschreiben. Zertifikat und Profil holt sich Xcode selbst,
# es muss dafür nur angemeldet sein. Die Buildnummer ist die Zahl der Commits, denn Apple nimmt jede nur einmal.
set -e
cd "${0:A:h}"
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
ziel=ausgabe/testflight nummer=$(git rev-list --count HEAD)
app=$ziel/bin/Handy.iOS/release_ios-arm64/FolienheldHandy.app archiv=$ziel/Folienheld.xcarchive

an_apple() {   # $1: export legt die fertige App nach $ziel/fertig, upload schickt sie zu Apple
  plutil -create xml1 $ziel/wege.plist
  for wert in "method -string app-store-connect" "destination -string $1" "teamID -string W5SXNB95RM" "signingStyle -string automatic" "manageAppVersionAndBuildNumber -bool NO"; do
    plutil -insert ${(z)wert} $ziel/wege.plist
  done
  xcodebuild -exportArchive -archivePath $archiv -exportOptionsPlist $ziel/wege.plist -exportPath $ziel/fertig -allowProvisioningUpdates > $ziel/$1.txt 2>&1 \
    || { grep -E 'error:|Error' $ziel/$1.txt | sort -u | head; exit 1 }
}

if [[ $1 == hochladen ]]; then
  [[ $(plutil -extract CFBundleVersion raw $app/Info.plist) == $nummer && -z $(git status --porcelain .) ]] || { echo "✗ Erst einchecken, dann neu bauen."; exit 1 }
  an_apple upload; echo "✓ Build $nummer ist bei Apple"; exit
fi

mkdir -p $ziel; rm -rf $archiv $ziel/fertig $ziel/obj/Handy.iOS/*/AppManifest.plist(N)   # sonst übersieht das iOS-SDK Änderungen an Info.plist
$DOTNET_ROOT/dotnet build Handy.iOS -c Release -r ios-arm64 -p:EnableCodeSigning=false -p:ApplicationId=at.folienheld.handy -p:ApplicationVersion=$nummer \
  --artifacts-path $ziel > $ziel/bau.txt 2>&1 || { grep -hE 'error' $ziel/bau.txt | sort -u; exit 1 }
# Ein Archiv, wie es Xcode anlegt. Die richtige Signatur kommt erst beim Export, vorher muss nur irgendeine da sein.
mkdir -p $archiv/{Products/Applications,dSYMs}; ditto $app $archiv/Products/Applications/${app:t}
cp -R ${app:h}/*.dSYM $archiv/dSYMs/   # ohne sie sind Absturzberichte nicht zu lesen
for teil in $archiv/Products/Applications/${app:t}/Frameworks/*(N) $archiv/Products/Applications/${app:t}; do codesign --force --timestamp=none -s - $teil 2>/dev/null; done
plutil -create xml1 $archiv/Info.plist
plutil -insert ArchiveVersion -integer 2 $archiv/Info.plist; plutil -insert Name -string Folienheld $archiv/Info.plist
plutil -insert SchemeName -string Folienheld $archiv/Info.plist; plutil -insert CreationDate -date $(date -u +%Y-%m-%dT%H:%M:%SZ) $archiv/Info.plist
plutil -insert ApplicationProperties -json "$(plutil -convert json -o - $app/Info.plist | python3 -c '
import json, sys
i = json.load(sys.stdin)
print(json.dumps({k: i[k] for k in ("CFBundleIdentifier", "CFBundleShortVersionString", "CFBundleVersion")} | {"ApplicationPath": "Applications/FolienheldHandy.app", "Architectures": ["arm64"], "SigningIdentity": "", "Team": "W5SXNB95RM"}))')" $archiv/Info.plist
an_apple export; echo "✓ Build $nummer gebaut und signiert: $ziel/fertig"
