#!/bin/zsh
# Prüft die Logik des Prototyps ohne Geräte (rund 20 s).
set -e
cd "${0:A:h}"
export DOTNET_ROOT=~/Library/Developer/Folienheld/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
$DOTNET_ROOT/dotnet build Probe.Check -c Release -v q --artifacts-path ausgabe/bau-mac | grep -E 'error|warning' | sort -u || true
$DOTNET_ROOT/dotnet ausgabe/bau-mac/bin/Probe.Check/release/Probe.Check.dll
