#!/bin/sh
# party.sh [exe] : the five-player trial (PlanetSharedTrial) on this computer; build it first with PRIMAL/World/Build Shared Planet Trial
cd "$(dirname "$0")/../.."; exe=${1:-Builds/PlanetShared/Primal.exe}; out=$(cygpath -w "$PWD/Temp/Trials/party"); run=$(date +%s); mkdir -p Temp/Trials/party; rm -f Temp/Trials/party/shared-*.txt Temp/Trials/party/flag-*
set="$LOCALAPPDATA/../LocalLow/DefaultCompany/OldGame/settings.json"; [ -f "$set" ] && cp "$set" Temp/Trials/party/settings.keep; trap '[ -f Temp/Trials/party/settings.keep ] && mv Temp/Trials/party/settings.keep "$set"' EXIT # the five programs share the player's settings
for n in host p1 p2 p3 p4; do "$exe" -locallobby $n -sharedtrial $run -out "$out" -screen-fullscreen 0 -screen-width 640 -screen-height 360 -logFile "$out\\log-$n.txt" & done; wait
for n in host p1 p2 p3 p4; do echo "$n: $(tail -1 Temp/Trials/party/shared-$n.txt)"; grep FAIL Temp/Trials/party/shared-$n.txt | cut -c1-240; done
