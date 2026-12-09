#!/usr/bin/env bash
# Takes the reference screenshots: fixed scenes that a refactor must not change.
#   tools/ref-shots.sh out-dir        (needs xvfb-run; build the game first)
# Compare two runs with tools/compare-shots.py before-dir after-dir.
set -euo pipefail
out="$(mkdir -p "$1" && cd "$1" && pwd)"
root="$(cd "$(dirname "$0")/.." && pwd)"
game="$root/src/Driftlanders.Client"
data="$(mktemp -d)"
cp "$root/tests/Driftlanders.Core.Tests/Fixtures/world-0.1.1.sav" "$data/world.sav"

shot() {
  local name="$1"; shift
  (cd "$game" && xvfb-run -a -s '-screen 0 1280x720x24' dotnet run --no-build -- \
     --no-update --still --data-dir="$data" --name=Miller --quit-after=3 --screenshot="$out/$name.png" "$@" >/dev/null 2>&1)
  echo "$name"
}

shot surface      --solo --seed=42 --time=0.5
shot walls        --solo --seed=42 --time=0.5 --demo-walls
shot torches      --solo --seed=42 --time=0 --demo-torches
shot tunnel       --solo --seed=42 --time=0.5 --demo-cave=tunnel
shot shaft        --solo --seed=42 --time=0.5 --demo-cave=shaft
shot coast        --solo --seed=42 --time=0.5 --demo-coast=1 --zoom=0.5
shot inventory    --solo --seed=42 --time=0.5 --drops=8 --inventory --give=Torch:5,Fero:10,OakBeam:12
shot crafting     --solo --seed=42 --time=0.5 --give=OakLog:20 --inventory --inspect=OakBeam
shot select       --solo --seed=42 --time=0.5 --logs=5 --mouse=350,200
shot menu         --solo --seed=42 --time=0.5 --menu
shot title
shot saved-world  --solo --load
