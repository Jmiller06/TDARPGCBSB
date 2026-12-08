#!/usr/bin/env bash
# Runs a host and a joining player on this machine with bots for ten seconds
# and prints the last log line of each. Both should list the same players and drops.
#   tools/coop-check.sh        (needs xvfb-run; build the game first)
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root/src/Driftlanders.Client"
tmp="$(mktemp -d)"
run() { xvfb-run -a -s '-screen 0 1280x720x24' dotnet run --no-build -- --no-update --no-upnp --log "$@"; }
run --host --seed=42 --port=7791 --bot=dig --name=Miller --drops=6 --data-dir="$tmp/h" --save-at=9 --quit-after=11 > "$tmp/host.log" 2>&1 &
sleep 3
run --join=127.0.0.1 --port=7791 --bot=chop --name=Robin --data-dir="$tmp/c" --quit-after=7.5 > "$tmp/join.log" 2>&1 || true
wait
grep "World saved" "$tmp/host.log" || echo "NOT SAVED"
grep "t=7" "$tmp/host.log" | tail -1
grep "client" "$tmp/join.log" | tail -1
