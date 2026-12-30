#!/bin/zsh
# Prüft die Webseite in docs/ und bringt sie auf folienheld.at:  Scripts/webseite.sh  prüft nur,  Scripts/webseite.sh hochladen  lädt danach hoch.
# Braucht einen Eintrag „folienheld“ in ~/.ssh/config. Ist ein Link tot oder steht noch eine SERVER-Notiz auf einer Seite, wird nichts hochgeladen.
set -euo pipefail; setopt extended_glob
cd ${0:A:h}/../docs
gut=1
nein() { print "✗ $1"; gut=0 }

for seite in *.html; do
  [[ $(<$seite) == *'SERVER:'* ]] && nein "$seite: Notiz bei SERVER ist offen"
  for ziel in $(grep -oE '(href|src)="[^"#]+' $seite | cut -d'"' -f2 | grep -vE '^(https?|mailto):' | sort -u); do [[ -e $ziel ]] || nein "$seite: $ziel fehlt"; done
done
netz=()
for adresse in $(grep -ohE '"https?://[^"]+' *.html | cut -c2- | sort -u); do
  if [[ $adresse == https://folienheld.at/* ]]; then [[ -e ./${adresse#https://folienheld.at/} ]] || nein "$adresse fehlt in docs/"; else netz+=(-o /dev/null $adresse); fi
done
while read -r stand adresse; do   # alle zugleich, und wer nicht gleich antwortet, bekommt noch zwei Versuche
  case $stand in
    200|206) print "✓ $adresse" ;;
    000) print "? $adresse ist gerade nicht erreichbar" ;;   # Störung beim anderen, kein toter Link
    *) nein "$adresse antwortet mit $stand" ;;
  esac
done < <(curl -sLZ --retry 2 --retry-all-errors --retry-delay 1 -m 12 -r 0-0 -w '%{http_code} %{url}\n' $netz || true)
(( gut )) || exit 1
[[ ${1:-} == hochladen ]] || { print "Alles in Ordnung. Hochladen: $0 hochladen"; exit 0 }

# „*“ statt „.“: Sonst bekäme der Ordner auf dem Server die Zugriffsrechte von docs/
COPYFILE_DISABLE=1 tar -c --no-xattrs --exclude .DS_Store -f - * .htaccess | ssh folienheld 'tar -x -f - -C httpdocs'
for datei in **/*~*.php(.); do curl -sf -m 30 https://folienheld.at/$datei | cmp -s - $datei || nein "$datei ist dort anders"; done
server=(.htaccess **/*.php)   # Die führt der Server aus, von außen sieht man sie nicht. Die Seiten oben kamen also schon durch seite.php.
ssh folienheld "cd httpdocs && cat $server" | cmp -s - <(cat $server) || nein "$server: dort steht etwas anderes"
curl -sf -m 30 https://folienheld.at/statistik/ | grep -q '</html>' || nein "statistik/ geht nicht"
(( gut )) && print "✓ https://folienheld.at ist aktuell"
