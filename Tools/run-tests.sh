#!/usr/bin/env bash
# Run the plain-C# tests (game code with no UnityEngine dependency) on the .NET runtime
# bundled with the Unity editor. No license and no NuGet needed.
#
#   Tools/run-tests.sh            # everything
#   Tools/run-tests.sh Garage     # only Rules/Core, Rules/Garage and their tests
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="${UNITY_VERSION:-$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")}"
[[ "$VERSION" == UnknownUnityVersion || -z "$VERSION" ]] && VERSION=6000.7.1f1
SDK="${UNITY_EDITOR_DATA:-$HOME/Unity/Hub/Editor/$VERSION/Editor/Data}/DotNetSdk"
DOTNET="$SDK/dotnet"
CSC="$(ls -d "$SDK"/sdk/*/Roslyn/bincore/csc.dll | head -1)"
RUNTIME="$(ls "$SDK/shared/Microsoft.NETCore.App" | sort -V | tail -1)"
REFDIR="$(ls -d "$SDK"/packs/Microsoft.NETCore.App.Ref/*/ref/net* | sort -V | tail -1)"
TFM="$(basename "$REFDIR")"
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT

# Code under test: Unity-free files only.
SOURCES=(
  "$ROOT/Assets/Scripts/Haptics/Linux/Evdev.cs"
  "$ROOT/Assets/Scripts/Controls/DriveMath.cs"
  "$ROOT"/Assets/Scripts/Cars/{PaintJob,RustPattern}.cs
  "$ROOT/Assets/Scripts/Animation/PlayerLook.cs"
  "$ROOT"/Assets/Scripts/Cars/{CarPanels,PanelEffects}.cs
  "$ROOT/Assets/Scripts/Cars/CarDamageState.cs"
  "$ROOT/Assets/Scripts/Cars/CarDamageCopy.cs"
  "$ROOT/Assets/Scripts/Cars/SurfaceGrip.cs"
  "$ROOT"/Assets/Scripts/Cars/{FlipRules,HandbrakeMath,LampRules,StopHold,DashRules,CarPartNames}.cs
  "$ROOT"/Assets/Scripts/Cars/{StretchMap,BodyShape,CrackPattern,RocketState,RocketSound,Leftovers}.cs
  "$ROOT"/Assets/Scripts/Cars/{EngineSound,CarNoise,HornState,WheelTracks}.cs
  "$ROOT"/Assets/Scripts/Sound/{Synth,SoundRecipes,SoundMix,FootNoise}.cs
  "$ROOT"/Assets/Scripts/Cargo/{CargoPlaces,CargoSnag,HandOver}.cs
  "$ROOT/Assets/Scripts/Towing/WinchMath.cs"
  "$ROOT/Assets/Scripts/Animation/Swing.cs"
  "$ROOT"/Assets/Scripts/CameraRig/{ViewMath,WatchRules}.cs
  "$ROOT"/Assets/Scripts/Animation/{PlayerPose,PlayerPose.Emotes,PlayerPose.Moves,PlayerPose.Effort,BoardingMoves,PlayerBody,WalkerMotion,WalkerPoser}.cs
  "$ROOT"/Assets/Scripts/OnFoot/{ChoiceWheel,Emotes,ActionState,ThrowMath}.cs
  "$ROOT/Assets/Scripts/OnFoot/WalkMath.cs"
  "$ROOT/Assets/Scripts/OnFoot/FootWatch.cs"
  "$ROOT/Assets/Scripts/OnFoot/CarryMath.cs"
  "$ROOT"/Assets/Scripts/OnFoot/{PushMath,MantleMath,HelpMath}.cs
  "$ROOT"/Assets/Scripts/OnFoot/{BoardingRules,PassengerRules}.cs
  "$ROOT/Assets/Scripts/Controls/BindingRules.cs"
  "$ROOT"/Assets/Scripts/Controls/{ControlLayout,InputState}.cs
  "$ROOT/Assets/Scripts/Controls/ControlsFile.cs"
  "$ROOT"/Assets/Scripts/Menus/{MenuFocus,KaChing,TagRules,DamageWords,HintRules,PingWheel,MarkerMath,DashLayout}.cs
  "$ROOT"/Assets/Scripts/Settings/{QualityRules,SettingsRules,DisplayRules}.cs
  "$ROOT"/Assets/Scripts/Editor/Checks/{CheckReport,FbxFile,ModelRules,CarRules,SceneText,MotionWatch,MountainRules}.cs
)
# Unity-free, and built on Rules/Mountain, so they are tested with it.
WORLD=("$ROOT"/Assets/Scripts/World/{StageGround,StageProps,WeatherMath,TruckRoute,SlideClock,AnimalMind,LifeCodec,LifeSounds,StormMath,StormSound,GroundPaint,SledSpots}.cs "$ROOT"/Assets/Scripts/OnFoot/{SledMath,WeightMath,TrolleyMath,UnstuckRules}.cs)
REPLAY=("$ROOT"/Assets/Scripts/Replay/{CrashClip,CrashRecorder,ReplayCodec,ReplayView,ReplayGround}.cs)
TESTS=("$ROOT"/Tools/tests/*.cs)
if [[ $# -gt 0 ]]; then
  mapfile -t SOURCES < <(find "$ROOT/Assets/Scripts/Rules/Core" "$ROOT/Assets/Scripts/Rules/$1" -name '*.cs')
  TESTS=("$ROOT"/Tools/tests/{Main,CoreTests}.cs "$ROOT/Tools/tests/$1Tests.cs")
  if [[ "$1" == Mountain ]]; then SOURCES+=("${WORLD[@]}"); TESTS+=("$ROOT"/Tools/tests/{World,Life,Storm}Tests.cs); fi
else
  mapfile -t -O "${#SOURCES[@]}" SOURCES < <(find "$ROOT/Assets/Scripts/Rules" -name '*.cs')
  SOURCES+=("$ROOT"/Assets/Scripts/Radio/{RadioCodec,RadioTransmitter,RadioReceiver,VoiceBuffer,ProximityVoice,ProximityMixer,VoiceMix}.cs "${WORLD[@]}" "${REPLAY[@]}")
fi

refs=()
for dll in "$REFDIR"/*.dll; do refs+=(-r:"$dll"); done

"$DOTNET" "$CSC" -nologo -noconfig -nostdlib -target:exe -optimize+ -langversion:latest -nullable:disable -out:"$OUT/tests.dll" \
  "${refs[@]}" "${SOURCES[@]}" "${TESTS[@]}"

cat > "$OUT/tests.runtimeconfig.json" <<JSON
{ "runtimeOptions": { "tfm": "$TFM", "framework": { "name": "Microsoft.NETCore.App", "version": "$RUNTIME" } } }
JSON

"$DOTNET" "$OUT/tests.dll"
