#!/bin/zsh
# Prüft den Kern ohne Geräte (rund 30 s). ./pruefen.sh Noise Routes prüft nur diese Teile.
cd "${0:A:h}"
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
$DOTNET_ROOT/dotnet build Pruefung -c Release -v q --artifacts-path ausgabe > ausgabe/bau.txt 2>&1 || { grep -E 'error|warning' ausgabe/bau.txt | sort -u; exit 1 }
$DOTNET_ROOT/dotnet ausgabe/bin/Pruefung/release/Pruefung.dll $@
