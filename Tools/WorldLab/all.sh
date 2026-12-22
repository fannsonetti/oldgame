#!/bin/sh
# all.sh: builds the lab, then runs the baseline and the checks of four seeds and four other sizes side by side. Prints what fails; the full text is in out/.
cd "$(dirname "$0")"; dotnet build -c Release -v q 2>&1 | grep -E " error " | sort -u | head -5 | grep . && exit 1; L="dotnet bin/Release/net10.0/WorldLab.dll"
run(){ $L check $1 > out/$2.txt 2>&1; echo "== $1: $(tail -1 out/$2.txt)"; grep "^FAIL" out/$2.txt; }
($L baseline | tail -1) & for s in 1 2 7 42; do run seeds=$s c$s & done; wait
for z in 4 8 64; do run "seeds=1,42 size=$z" z$z & done; wait; run "seeds=1 size=128" z128
