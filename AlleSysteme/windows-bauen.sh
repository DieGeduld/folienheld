#!/bin/zsh
# Baut die App für Windows auf dem Mac nach ausgabe/windows/Folienheld und übersetzt die Prüfungen dazu. Ausführen lässt sie sich hier nicht:
# Das macht GitHub, siehe .github/workflows/alle-systeme.yml.
set -e
cd "${0:A:h}"
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
$DOTNET_ROOT/dotnet build Pruefung.Rechner -c Release -v q --artifacts-path ausgabe/fuer-windows -p:MitWindows=true
rm -rf ausgabe/windows/Folienheld
$DOTNET_ROOT/dotnet publish Rechner.Windows -c Release -v q --artifacts-path ausgabe/fuer-windows -r ${1:-win-x64} --self-contained -o ausgabe/windows/Folienheld
du -sh ausgabe/windows/Folienheld
