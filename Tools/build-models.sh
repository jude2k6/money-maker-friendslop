#!/usr/bin/env bash
# Rebuild the game's models (Assets/Art/Models) from the Blender scripts in Tools/blender.
#
#   Tools/build-models.sh                                  # everything
#   Tools/build-models.sh vehicles --only JunkCar          # one model
#   Tools/build-models.sh lineup /tmp/lineup.png            # every model to scale beside the player
#   Tools/build-models.sh cargo --preview /tmp/previews    # also render pictures to check
set -euo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/blender"
command -v blender >/dev/null || { echo "Blender isn't on PATH"; exit 2; }

if [[ "${1:-}" == lineup ]]; then
  exec blender -b --factory-startup --python-exit-code 1 --python "$DIR/lineup.py" -- "${2:?Give a .png to write}" >/dev/null
fi

if [[ $# -gt 0 ]]; then scripts=("$DIR/$1.py"); shift
else scripts=("$DIR/vehicles.py" "$DIR/cargo.py" "$DIR/scenery.py" "$DIR/characters.py"); fi
for script in "${scripts[@]}"; do
  blender -b --factory-startup --python-exit-code 1 --python "$script" -- "$@" | grep -E '^MODEL|^  JOINT|Error|No such model'
done
