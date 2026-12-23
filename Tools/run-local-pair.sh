#!/usr/bin/env bash
# Start a host and a client of the Linux build side by side, already connected.
#   Tools/run-local-pair.sh          # 1 host + 1 client
#   Tools/run-local-pair.sh 3        # 1 host + 3 clients (the full crew of 4)
# Combine with Tools/lag.sh on to test with real lag. Close the windows to stop.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
EXE="$(ls "$ROOT"/Builds/Linux/*.x86_64 2>/dev/null | head -1 || true)"
[[ -n "$EXE" ]] || { echo "No build in Builds/Linux. Run Tools/build-linux.sh first."; exit 2; }
CLIENTS="${1:-1}"
WIN=(-screen-fullscreen 0 -screen-width 960 -screen-height 540)

"$EXE" "${WIN[@]}" -host -logFile "$ROOT/Logs/host.log" &
sleep 3 # let the host start listening
for i in $(seq 1 "$CLIENTS"); do
  "$EXE" "${WIN[@]}" -join 127.0.0.1 -player "$i" -logFile "$ROOT/Logs/client$i.log" &
done
echo "Started host + $CLIENTS client(s). Logs in $ROOT/Logs/."
wait
