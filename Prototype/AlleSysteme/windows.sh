#!/bin/zsh
# Prüft vom Mac aus einen Windows-PC, auf dem Einrichten.cmd gelaufen ist: ./windows.sh name@192.168.1.23
# Der Mac spielt dabei das Handy. Der PC muss entsperrt und PowerPoint geschlossen sein. Dauert rund eine Minute.
# Mit „netz“ oder „powerpoint“ dahinter läuft nur dieser Teil. „netz“ braucht keinen freien Bildschirm. „iphone“ ist wie „netz“, aber
# mit einem echten iPhone im selben WLAN, auf dem die Probe offen ist. „laser“ prüft den Laserpunkt über einer laufenden PowerPoint-Show.
# „bluetooth“ und „bluetoothlaser“ sind dasselbe wie „iphone“ und „laser“, nur über Bluetooth und immer mit einem echten iPhone.
cd "${0:A:h}"; ziel=${1:?Aufruf: ./windows.sh name@192.168.1.23}; d=~/Library/Developer/Folienheld
ssh=(-F /dev/null -i $d/windows-schluessel -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=6 -o ServerAliveInterval=5
     -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile=$d/windows-known-hosts -o LogLevel=ERROR)
ssh $ssh $ziel 'if not exist Folienheld-Probe mkdir Folienheld-Probe' && scp -q $ssh Windows/* $ziel:Folienheld-Probe/ || exit 1
if [[ $2 == iphone ]]; then 2=netz; elif [[ $2 != bluetooth* ]]; then ausgabe/Folienheld-Probe.app/Contents/MacOS/Folienheld-Probe --rolle handy 2> /dev/null & trap "kill $!" EXIT; fi
ssh $ssh $ziel 'powershell -NoProfile -ExecutionPolicy Bypass -File Folienheld-Probe\lauf.ps1 -Start '${2:+-Teil $2}
