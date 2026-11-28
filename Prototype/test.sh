#!/bin/zsh
# Abnahmetest M1, Teil Blättern. Voraussetzung: Bildschirmpräsentation läuft.
cd "${0:A:h}"
fails=0; times=()
P() { perl -e 'alarm shift; exec @ARGV' 15 osascript ../Mac/Sources/ppt.applescript "$@" 2>&1 }
pos() { P state | cut -f2 }
now() { perl -MTime::HiRes=time -e 'printf "%d\n", time*1000' }
step() { # step <befehl> [arg] <erwartete position>
  local t0=$(now); P "${@[1,-2]}" >/dev/null; local t1=$(now)
  local got=$(pos); times+=$((t1 - t0))
  if [[ $got == ${@[-1]} ]]; then echo "ok   $* -> $got ($((t1 - t0)) ms)"
  else echo "FAIL $* -> $got"; ((fails++)); fi
}

echo "== 20 gemischte Befehle"
step goto 1 1
exp=1
for c in next next next prev next next prev prev next next next next prev next next next prev prev next next; do
  [[ $c == next ]] && ((exp++)) || ((exp--))
  step $c $exp
done

echo "== Direkte Sprünge"
step goto 20 20; step goto 3 3; step goto 14 14

sorted=(${(on)times})
echo "== Befehle: ${#times}, Median $sorted[$(( (${#sorted} + 1) / 2 ))] ms, Max $sorted[-1] ms, Fehler: $fails"

echo "== Folieninfo (nr hidden klickschritte), nur Folien mit Aufbau"
P slides | awk '$3 > 0'
echo "== Notizen: Folien mit Text"
P notes | awk '/^### /{n=$2; next} length($0)>0 {has[n]=1} END{c=0; for(k in has)c++; print c " von " n}'
echo "== Export"
out=~/Library/Containers/com.microsoft.Powerpoint/Data/Library/Caches/Folienheld/rp_test.pdf; mkdir -p ${out:h}; rm -f $out
t0=$(now); P export $out >/dev/null; echo "PDF $(( $(now) - t0 )) ms, $(python3 -c "import re;print(len(re.findall(rb'/Type\s*/Page[^s]',open('$out','rb').read())))") Seiten"
echo "== Fehler gesamt: $fails"
