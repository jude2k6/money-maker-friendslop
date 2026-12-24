#!/usr/bin/env bash
# Build the Linux player headless. Needs an activated Unity license.
#
#   Tools/build-linux.sh          # release build to Builds/Linux
#   Tools/build-linux.sh -dev     # development build (profiler, debugger, dev console)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="${UNITY_VERSION:-$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")}"
[[ "$VERSION" == UnknownUnityVersion || -z "$VERSION" ]] && VERSION=6000.7.1f1
UNITY="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/$VERSION/Editor/Unity}"
LOG="$ROOT/Logs/build-linux.log"

[[ -x "$UNITY" ]] || { echo "Unity $VERSION not found at $UNITY (set UNITY_EDITOR)"; exit 2; }
mkdir -p "$ROOT/Logs"

echo "Building with Unity $VERSION, log: $LOG"
set +e
"$UNITY" -batchmode -quit -nographics -projectPath "$ROOT" -buildTarget Linux64 \
  -executeMethod Downhill.EditorTools.BuildScript.BuildLinux -logFile "$LOG" "$@"
code=$?
set -e

grep -E "Linux build|error CS|No valid Unity Editor license|another Unity instance" "$LOG" || true
if [[ $code -eq 0 ]]; then
  echo "Done: $(ls "$ROOT"/Builds/Linux/*.x86_64)"
else
  echo "Build failed (exit $code). See $LOG"
  if grep -q "another Unity instance" "$LOG" 2>/dev/null; then
    echo "The project is open in the editor. Close it, or build from there with Downhill > Build Linux Player."
  fi
fi
exit $code
