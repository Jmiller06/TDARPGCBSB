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
shot walls-east   --solo --seed=42 --time=0.5 --demo-walls=east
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

# 0.2.1 to 0.2.4 features (added for the 0.3 refactor).
shot doors        --solo --seed=42 --time=0.5 --demo-doors
shot doors-open   --solo --seed=42 --time=0.5 --demo-doors=open
shot fences       --solo --seed=42 --time=0.5 --demo-fences
shot floor        --solo --seed=42 --time=0.5 --demo-floor
shot floor-void   --solo --seed=42 --time=0.5 --demo-floor=void
shot stairs       --solo --seed=42 --time=0.5 --demo-stairs
shot stairs-railed --solo --seed=42 --time=0.5 --demo-stairs=railed
shot cot          --solo --seed=42 --time=0.5 --demo-cot
shot stone-night  --solo --seed=42 --time=0 --demo-stone
shot grub         --solo --seed=42 --time=0.5 --demo-grub
shot platforms    --solo --seed=42 --time=0.5 --demo-platforms
shot roof-night   --solo --seed=42 --time=0 --demo-platforms=roof
shot room         --solo --seed=42 --time=0.5 --demo-platforms=room
shot gravel       --solo --seed=42 --time=0.5 --demo-gravel=3
shot doom         --solo --seed=42 --time=0.5 --doom=dazed
shot kiln         --solo --seed=42 --time=0.5 --demo-stone --inventory --give=Charcoal:5,Fero:10
