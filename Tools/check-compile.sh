#!/usr/bin/env bash
# Compile the project's scripts with the C# compiler bundled in the Unity editor, without
# launching Unity (so it works with no license). Catches compile errors and warnings, but it
# is not a full Unity compile: no asmdefs, no Unity analyzers, no NGO code generation, and
# NGO itself is replaced by the signature stubs in Tools/compile-stubs.
#
#   Tools/check-compile.sh            # Linux player build + editor
#   UNITY_VERSION=6000.7.1f1 Tools/check-compile.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="${UNITY_VERSION:-$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")}"
[[ "$VERSION" == UnknownUnityVersion || -z "$VERSION" ]] && VERSION=6000.7.1f1
DATA="${UNITY_EDITOR_DATA:-$HOME/Unity/Hub/Editor/$VERSION/Editor/Data}"
DOTNET="$DATA/DotNetSdk/dotnet"
CSC="$(ls -d "$DATA"/DotNetSdk/sdk/*/Roslyn/bincore/csc.dll | head -1)"
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT

[[ -x "$DOTNET" && -f "$CSC" ]] || { echo "Unity $VERSION not found at $DATA (set UNITY_EDITOR_DATA)"; exit 2; }

refs=(-r:"$DATA/NetStandard/ref/2.1.0/netstandard.dll")
for dll in "$DATA"/Managed/UnityEngine/UnityEngine*.dll; do refs+=(-r:"$dll"); done

mapfile -t runtime < <(find "$ROOT/Assets" -name '*.cs' -not -path '*/Editor/*' | sort)
mapfile -t editor < <(find "$ROOT/Assets" -name '*.cs' -path '*/Editor/*' | sort)

# Unity defines UNITY_<version>_OR_NEWER for every version up to the current one.
versions=()
for y in 2019 2020 2021 2022 2023; do for m in 1 2 3 4; do versions+=(-define:UNITY_${y}_${m}_OR_NEWER); done; done
for m in 0 1 2 3 4 5 6 7; do versions+=(-define:UNITY_6000_${m}_OR_NEWER); done

# Active Input Handling is "Both": legacy Input Manager and the Input System.
common=(-nologo -noconfig -nostdlib -target:library -langversion:9 -nullable:disable -warn:4 "${versions[@]}"
        -define:ENABLE_LEGACY_INPUT_MANAGER -define:ENABLE_INPUT_SYSTEM -define:ENABLE_PHYSICS)

# Input System: compiled from the real package source that ships in the editor (no stubs),
# once per Unity version, then cached.
IS_SRC="$DATA/Resources/PackageManager/BuiltInPackages/com.unity.inputsystem/InputSystem"
IS_CACHE="${XDG_CACHE_HOME:-$HOME/.cache}/downhill-check-compile/$VERSION"
IS_DLL="$IS_CACHE/Unity.InputSystem.dll"
if [[ ! -f "$IS_DLL" ]]; then
  echo "== Input System (first run only, cached in $IS_CACHE)"
  mkdir -p "$IS_CACHE"
  (cd "$IS_SRC" && find . -name '*.cs' -not -path './Editor/*' -not -path '*/Plugins/InputForUI/*') | sed "s#^\.#$IS_SRC#" > "$IS_CACHE/files.txt"
  "$DOTNET" "$CSC" "${common[@]}" "${refs[@]}" -unsafe -warn:0 -define:UNITY_STANDALONE_LINUX -define:UNITY_STANDALONE \
    -define:UNITY_INPUT_SYSTEM_ENABLE_PHYSICS -out:"$IS_DLL" @"$IS_CACHE/files.txt"
fi
refs+=(-r:"$IS_DLL")

# Netcode for GameObjects: compile against signature stubs (see Tools/compile-stubs), not the
# real package, which would need Entities, Burst and Collections built too.
"$DOTNET" "$CSC" "${common[@]}" "${refs[@]}" -nowarn:0067,0649,0414 -out:"$OUT/Unity.Netcode.Stubs.dll" "$ROOT"/Tools/compile-stubs/*.cs
refs+=(-r:"$OUT/Unity.Netcode.Stubs.dll")

echo "== Linux player ($VERSION): ${#runtime[@]} files"
"$DOTNET" "$CSC" "${common[@]}" "${refs[@]}" -define:UNITY_STANDALONE_LINUX -define:UNITY_STANDALONE \
  -out:"$OUT/Player.dll" "${runtime[@]}"

echo "== Editor: ${#runtime[@]} + ${#editor[@]} files"
"$DOTNET" "$CSC" "${common[@]}" "${refs[@]}" $(for dll in "$DATA"/Managed/UnityEngine/UnityEditor*.dll; do [[ -f "$dll" ]] && echo "-r:$dll"; done) \
  -define:UNITY_EDITOR -define:UNITY_EDITOR_LINUX -define:UNITY_STANDALONE_LINUX \
  -out:"$OUT/Editor.dll" "${runtime[@]}" "${editor[@]}"

echo "OK: both compile."
