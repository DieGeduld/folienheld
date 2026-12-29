#!/bin/zsh
# Packt die App aus mac-bauen.sh zum Weitergeben nach ausgabe/paket: Folienheld-Mac.dmg zum Installieren, Folienheld-Mac.zip für den Update-Knopf.
# ./mac-paket.sh v0.4.0 hängt beide danach an den Entwurf dieser Veröffentlichung, öffentlich macht es nichts.
# Vorher sieht Apple beide auf Schadsoftware durch („Notarisierung“), sonst sperrt macOS sie auf fremden Macs. Meist dauert das ein paar Minuten. Bricht
# es ab, einfach noch einmal starten. Den Zugang dafür legt man einmal im Schlüsselbund an, mit einem app-spezifischen Passwort von account.apple.com:
# xcrun notarytool store-credentials folienheld --apple-id … --team-id W5SXNB95RM
set -e
cd "${0:A:h}"
app=ausgabe/mac/bin/Rechner.Mac/release_osx-arm64/Folienheld-Test.app paket=ausgabe/paket dmg=ausgabe/paket/Folienheld-Mac.dmg zip=ausgabe/paket/Folienheld-Mac.zip
nummer=$(plutil -extract CFBundleShortVersionString raw $app/Contents/Info.plist)
[[ -z $1 || $1 == v$nummer ]] || { echo "✗ Gebaut ist $nummer, nicht $1."; exit 1 }

# Heftet Apples Bestätigung an $1, dann gilt sie auch ohne Internet. Gibt es noch keine, kommt zuerst $2 zu Apple.
bestaetigen() {
  xcrun stapler staple -q $1 2> /dev/null && return
  xcrun notarytool submit $2 --keychain-profile folienheld --wait | tee $paket/apple.txt
  xcrun stapler staple -q $1 || { xcrun notarytool log $(awk '$1 == "id:" {print $2; exit}' $paket/apple.txt) --keychain-profile folienheld; exit 1 }
}
packen() { ditto -c -k --norsrc --keepParent $app $zip }

rm -rf $paket; mkdir -p $paket/inhalt
packen; bestaetigen $app $zip; packen

# Das Fenster des DMG: Bild, Größe und Plätze der Symbole stehen in DS_Store. Zum Ändern ein beschreibbares Abbild machen (-format UDRW), im Finder
# zurechtrücken und die .DS_Store von dort herausholen. Sie gilt nur für genau diese Namen, auch den des Abbilds.
ditto $app $paket/inhalt/Folienheld-Test.app; ln -s /Applications $paket/inhalt/Programme
cp Rechner.Mac/dmg/DS_Store $paket/inhalt/.DS_Store; cp Rechner.Mac/dmg/hintergrund.tiff $paket/inhalt/.hintergrund.tiff
hdiutil create -quiet -srcfolder $paket/inhalt -volname Folienheld -fs HFS+ -format ULMO $dmg
codesign --timestamp -s "Developer ID Application" $dmg
bestaetigen $dmg $dmg
# So urteilt auch ein fremder Mac. Zwei Zeilen, denn mit && dazwischen liefe das Skript trotz eines Neins weiter.
spctl -a -t exec -v $app
spctl -a -t open --context context:primary-signature -v $dmg
echo "✓ $nummer: $(du -m $dmg | cut -f1) MB zum Installieren, $(du -m $zip | cut -f1) MB als Update"

[[ -n $1 ]] || exit 0
gh release download $1 -p version.txt -O $paket/version.txt
zeilen=("${(@f)$(<$paket/version.txt)}")   # Nummer und Prüfsumme für Windows, die dritte Zeile gehört dem Mac
print -l $zeilen[1,2] $(shasum -a 256 $zip | cut -d' ' -f1) > $paket/version.txt
gh release upload $1 $dmg $zip $paket/version.txt --clobber && cat $paket/version.txt
