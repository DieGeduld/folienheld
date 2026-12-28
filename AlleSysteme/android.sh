#!/bin/zsh
# Die App fürs Handy im Android-Emulator, so gebaut wie zum Ausliefern, gegen die App am Rechner mit nachgebautem PowerPoint.
#   ./android.sh               über die Netzwerkbrücke des Emulators, also wie im WLAN (gut 1 Minute, Bilder in ausgabe/bilder-android)
#   ./android.sh funk          über simuliertes Bluetooth, samt den Fragen nach der Erlaubnis (gut 1 Minute)
#   ./android.sh kern [Teile]  stattdessen dieselben Prüfungen wie pruefen.sh (gut 1 Minute), nicht zugleich mit diesem
# GERAET=folienheld-alt nimmt das virtuelle Handy mit dem ältesten Android, das die App annimmt.
# Googles Werkzeuge liegen neben .NET in ~/Library/Developer/Folienheld/android, auch die virtuellen Handys.
cd "${0:A:h}"; mkdir -p ausgabe
A=~/Library/Developer/Folienheld/android
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
export ANDROID_HOME=$A/sdk JAVA_HOME=$A/jdk ANDROID_USER_HOME=$A/home ANDROID_AVD_HOME=$A/avd
export ANDROID_SERIAL=emulator-5554 PATH=$A/sdk/platform-tools:$PATH
# Läuft schon eins, bleibt es danach auch an.
if ! pgrep -qf 'qemu-system.* -port 5554'; then
  cp ../iOS/Assets.xcassets/AppIcon.appiconset/icon-1024.png ausgabe/kamera.png   # Das sieht die Kamera. Der Test hält später den QR-Code davor.
  $A/sdk/emulator/emulator -avd ${GERAET:-folienheld} -port 5554 -camera-back imagefile:$PWD/ausgabe/kamera.png -no-window -no-audio -no-boot-anim -no-snapshot -gpu host -memory 3072 > ausgabe/emulator.txt 2>&1 & emulator=$!
  trap 'adb emu kill > /dev/null 2>&1; wait $emulator' EXIT   # Der nächste Lauf fände sonst eins, das gerade ausgeht.
fi
bauen() {   # Projekt, Fassung, Ziel
  $DOTNET_ROOT/dotnet build $1 -c $2 --artifacts-path $3 > ausgabe/$1.txt 2>&1 || { grep -E 'error|warning' ausgabe/$1.txt | sort -u; exit 1 }
}
aufspielen() {
  adb wait-for-device
  until [[ $(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r') == 1 ]]; do sleep 1; done
  adb install -r --no-incremental $1 > /dev/null || exit 1
}
if [[ $1 == kern ]]; then
  bauen Pruefung.Android Debug ausgabe/android
  aufspielen ausgabe/android/bin/Pruefung.Android/debug/*-Signed.apk
  adb logcat -c
  adb shell am start -n at.folienheld.kernpruefung/.Start ${2:+--es teile $2} > /dev/null
  # Stürzt sie ab, kommt der letzte Satz nie.
  perl -e 'alarm 90; exec @ARGV' adb logcat -v raw -s Folienheld:I DOTNET:E AndroidRuntime:E libc:F | awk '!/^-----/ {print; fflush()} /Alles in Ordnung|Prüfungen fehlgeschlagen|^Fatal signal/ {exit}' | tee ausgabe/lauf-android.txt
  adb uninstall at.folienheld.kernpruefung > /dev/null
  grep -q 'Alles in Ordnung' ausgabe/lauf-android.txt; exit
fi
if [[ $1 == funk && ! -x $A/bumble/bin/python ]]; then   # spielt den Funk des Rechners
  python3 -m venv $A/bumble && $A/bumble/bin/pip install -q bumble==0.0.236 grpcio==1.86.1 protobuf==7.37.1 || exit 1
fi
bauen Handy.Android Release ausgabe/android & handy=$!
bauen Pruefung.Rechner Release ausgabe
wait $handy || exit 1
aufspielen ausgabe/android/bin/Handy.Android/release/*-Signed.apk
pruefung=ausgabe/bin/Pruefung.Rechner/release
if [[ $1 == funk ]]; then
  $A/bumble/bin/python Pruefung.Android/funk.py 47899 > ausgabe/funk.txt 2>&1 & funk=$!
  until grep -q bereit ausgabe/funk.txt; do kill -0 $funk || { cat ausgabe/funk.txt; exit 1 }; sleep 0.5; done
fi
$DOTNET_ROOT/dotnet $pruefung/PruefungRechner.dll --${1:-android} $PWD/ausgabe/kamera.png 47899; ergebnis=$?
[[ -n $funk ]] && kill $funk
adb forward --remove-all
mkdir -p ausgabe/bilder-android; mv $pruefung/bilder/s*.png ausgabe/bilder-android/
exit $ergebnis
