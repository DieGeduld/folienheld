#!/bin/zsh
# Prüft beide Apps ohne Geräte und ohne PowerPoint (rund 15 s). ./pruefen-rechner.sh Remote Busy prüft nur diese Teile.
cd "${0:A:h}"
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
$DOTNET_ROOT/dotnet build Pruefung.Rechner -c Release -v q --artifacts-path ausgabe > ausgabe/bau-rechner.txt 2>&1 || { grep -E 'error|warning' ausgabe/bau-rechner.txt | sort -u; exit 1 }
./lizenzen.py pruefen || exit 1
$DOTNET_ROOT/dotnet ausgabe/bin/Pruefung.Rechner/release/PruefungRechner.dll $@
