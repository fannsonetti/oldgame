#!/bin/sh
# pairs.sh <sheet name> <view names...>: waits for the views and joins each with the old picture of the same place, old left, new right. Pictures go to Captures/Overworld/refinement.
cd "$(dirname "$0")/../.."; out=$1; shift; new=Captures/Overworld/refinement; mkdir -p $new; i=0
while [ ! -f Temp/PlanetViews/done.txt ] && [ $i -lt 55 ]; do sleep 2; i=$((i+1)); done; cat Temp/PlanetViews/done.txt || exit 1; files=""
for n in "$@"; do cp "Temp/PlanetViews/$n.png" $new/; old=Captures/Overworld/before-after/$n.png; [ -f $old ] && files="$files $old"; files="$files $new/$n.png"; done
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/WorldLab/sheet.ps1 "$new/_$out.png" 4 640 $files
