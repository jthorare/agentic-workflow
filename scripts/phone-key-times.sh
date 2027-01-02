#!/usr/bin/env bash
# scripts/phone-key-times.sh: how long a key takes on the phone app in the iPhone simulator, from the key to the drawn echo (issue 5742).
#
#   phone-key-times.sh [--keys N] [--device UDID] [--other-device UDID] [--bundle ID] [--driver PATH]
#   phone-key-times.sh --summary FILE     only print the numbers of a file of times
#
# The simulator is "sindri-mac Duo", found by its name. Another one may belong to someone else, and this deletes its time files and starts
# its app again: --device refuses every other UDID, and only --other-device names one on purpose. "booted" is never taken.
# Before: a Debug build of the app is installed there (scripts/ios-sim.sh --keep --device "sindri-mac Duo"), aw-ui-driver is built, and a computer
# is added (docs/ios/mac-box.md has a test one). It starts the app again with the UI driver and the probe on, and ends it when done.
# You unlock, connect and open ONE session's terminal. Its pane must run `cat` (in the test computer's stand-in: type cat, then Return), so
# that every key prints and nothing else does: a busy pane makes the times too short. Press Return between two runs.
# It then taps the key row's "Left" N times (100), one at a time. `cat` prints it as ^[[D. It prints p50 and p95 of:
#   key to picture here   the key leaves, the computer draws, the picture arrives and is read
#   key to paint          the same, and the app has recorded its drawing
# The next picture of any kind answers a key. The keyboard of iOS before the app and putting the drawing on the glass are not in the times.
# No key and no line of the pane is written down.
# Exit: 0 measured, 1 a key got no picture (5 such keys stop the run), 2 it could not be run. macOS bash 3.2.
set -euo pipefail

die() { echo "phone-key-times: $*" >&2; exit 2; }

# The nearest-rank percentile of the last word of each line.
summary() {
  [ -s "$2" ] || { echo "$1: no times"; return 0; }
  awk '{ print $NF }' "$2" | sort -n | awk -v name="$1" '
    { v[NR] = $1 }
    function rank(p,  r) { r = int(NR * p); if (r < NR * p) r++; return v[r < 1 ? 1 : r] }
    END { printf "%-22s n %4d   p50 %7.1f ms   p95 %7.1f ms   max %7.1f ms\n", name, NR, rank(0.50), rank(0.95), v[NR] }'
}

keys=100 device="" other="" bundle=com.example.sindri
want="sindri-mac Duo"
ROOT=$(cd "$(dirname "$0")/.." && pwd)
driver=$ROOT/artifacts/bin/Aw.UiDriver.Cli/debug/aw-ui-driver
while [ $# -gt 0 ]; do
  [ -n "${2:-}" ] || die "$1 needs a value"
  case "$1" in
    --summary) [ -f "$2" ] || die "no such file: $2"; summary "times" "$2"; exit 0 ;;
    --keys) keys=$2 ;;
    --device) device=$2 ;;
    --other-device) other=$2 ;;
    --bundle) bundle=$2 ;;
    --driver) driver=$2 ;;
    *) die "unknown argument $1" ;;
  esac
  shift 2
done
case "$keys" in '' | *[!0-9]*) die "--keys takes a number" ;; esac
# why: the echo of an arrow is 4 characters in a plain shell, and macOS holds 1024 in one typed line
[ "$keys" -ge 1 ] && [ "$keys" -le 250 ] || die "--keys is 1 to 250"
[ -x "$driver" ] || die "aw-ui-driver is not built: heavy --light dotnet build src/UiDriver/Aw.UiDriver.Cli"
[ "$device" != booted ] && [ "$other" != booted ] || die "\"booted\" can be anyone's simulator: it is never taken"
if [ -n "$other" ]; then
  [ -z "$device" ] || die "give --device or --other-device, not both"
  device=$other
else
  # shellcheck source=scripts/mac/common.sh
  . "$ROOT/scripts/mac/common.sh"
  duo=$(aw_sim_pick "$want" | cut -f1)
  [ -n "$duo" ] || die "no simulator is named \"$want\""
  [ -z "$device" ] || [ "$device" = "$duo" ] || die "$device is not \"$want\". To use it on purpose: --other-device $device"
  device=$duo
fi

data=$(xcrun simctl get_app_container "$device" "$bundle" data) || die "the app is not installed in that simulator: scripts/ios-sim.sh"
times=$data/tmp/key-times
dir=$data/tmp/aw-ui-driver
rm -f "$times" "$times.frame"
SIMCTL_CHILD_AW_UI_DRIVER=1 SIMCTL_CHILD_AW_UI_DRIVER_DIR="$dir" SIMCTL_CHILD_AW_SINDRI_TERMINAL_LATENCY="$times" \
  xcrun simctl launch --terminate-running-process "$device" "$bundle" >/dev/null || die "the app did not open"
# why: the driver and the probe live as long as the app does
trap 'xcrun simctl terminate "$device" "$bundle" >/dev/null 2>&1 || true' EXIT

drive() { "$driver" --dir "$dir" "$@" >/dev/null; }
drive ready --wait-ms 60000 || die "the UI driver did not answer: is it a Debug build?"
echo "Unlock, connect and open one session's terminal. Waiting up to 5 minutes for its key row."
"$driver" --dir "$dir" --timeout-ms 310000 wait-for --name Left --type Button --state enabled --wait-ms 300000 >/dev/null || die "no key row showed"
sleep 2   # the first pictures and the layout settle

count() { if [ -f "$times" ]; then wc -l < "$times" | tr -d ' '; else echo 0; fi; }
lost=0 i=0
while [ "$i" -lt "$keys" ]; do
  before=$(count)
  drive click --name Left --type Button || die "the key could not be tapped after $i keys"
  waited=0
  while [ "$(count)" -le "$before" ] && [ "$waited" -lt 110 ]; do sleep 0.05; waited=$((waited + 1)); done   # past the app's 5 s
  [ "$(count)" -gt "$before" ] || lost=$((lost + 1))
  i=$((i + 1))
  if [ "$lost" -ge 5 ]; then
    echo "phone-key-times: stopped, 5 of $i keys got no picture. Does the pane run \`cat\`, and is the terminal still live?" >&2
    exit 1
  fi
done

echo "keys $keys, without a picture $lost"
summary "key to picture here" "$times.frame"
summary "key to paint" "$times"
[ "$lost" = 0 ]
