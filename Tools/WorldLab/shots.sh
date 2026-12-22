#!/bin/sh
# shots.sh <sheet name> <columns> <width> <view names...>: keeps the last views in Captures/Overworld/biomes and joins them into one sheet
cd "$(dirname "$0")/../.."; out=$1 cols=$2 width=$3; shift 3; files=""; for n in "$@"; do cp "Temp/PlanetViews/$n.png" Captures/Overworld/biomes/ && files="$files Captures/Overworld/biomes/$n.png"; done
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/WorldLab/sheet.ps1 "Captures/Overworld/biomes/_$out.png" "$cols" "$width" $files
