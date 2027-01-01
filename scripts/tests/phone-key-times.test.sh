#!/usr/bin/env bash
# scripts/phone-key-times.sh against stub Mac tools and a stub UI driver: the simulator it takes and the ones it refuses, the summary of a
# file of times, the stop after keys that got no picture, and that the app is ended. No Xcode, no simulator, no app.
# Run: bash scripts/tests/phone-key-times.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the script under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
mac_stubs "$T/mac"
F=$MAC/fake
mac_stub sleep </dev/null   # why: a key that gets no picture is waited for 5 s
# The driver: a tap writes one time to both files, unless the pane shows nothing.
mac_stub driver <<'S'
case " $* " in *" click "*) [ -f "$F/deaf" ] || { mkdir -p "$S/container/tmp"; echo "1 phone 12.0" >>"$S/container/tmp/key-times"; echo 8.0 >>"$S/container/tmp/key-times.frame"; } ;; esac
exit 0
S
run() { mac_run "$MAC_BASH" "$ROOT/scripts/phone-key-times.sh" --driver "$MAC/bin/driver" "$@"; }
taps() { grep -c ' click ' "$MAC/calls/driver" 2>/dev/null; }

echo "== the summary"
i=0; while [ "$i" -lt 100 ]; do i=$((i + 1)); echo "$i a/b $i.0"; done >"$T/times"
run --summary "$T/times"; expect "p50, p95 and max of the last word of each line" 0 "n  100" "p50    50.0 ms" "p95    95.0 ms" "max   100.0 ms"
: >"$T/none"; run --summary "$T/none"; expect "an empty file says so" 0 "no times"

echo "== which simulator"
run; expect "no sindri-mac Duo: nothing is taken" 2 "no simulator is named \"sindri-mac Duo\""
sed -i.bak 's/{"name":"iPhone 18",/{"name":"iPhone Duo","udid":"THEIRS","state":"Booted","isAvailable":true},{"name":"sindri-mac Duo","udid":"OURS","state":"Shutdown","isAvailable":true},&/' "$F/devices.json"
calls_reset; run --keys 3; expect "takes sindri-mac Duo, also beside an open iPhone Duo" 0 "without a picture 0" "p50     8.0 ms" "p50    12.0 ms"
check "starts the app on it" called xcrun "simctl launch --terminate-running-process OURS com.example.sindri"
check "ends the app when done" called xcrun "simctl terminate OURS com.example.sindri"
check_not "touches no other simulator" grep -qE "THEIRS|booted" "$MAC/calls/xcrun"
calls_reset; run --device THEIRS; expect "--device refuses another one" 2 "--other-device THEIRS"
check_not "and starts nothing there" called xcrun "simctl launch"
run --device booted; expect "--device booted is refused" 2 "never taken"
run --other-device booted; expect "--other-device booted too" 2 "never taken"
calls_reset; run --keys 1 --device OURS; expect "--device with its own UDID" 0
calls_reset; run --keys 1 --other-device THEIRS; expect "--other-device takes it on purpose" 0
check "that one is started" called xcrun "simctl launch --terminate-running-process THEIRS"

echo "== keys that get no picture"
touch "$F/deaf"; calls_reset; run --keys 100; expect "stops after 5 and says what to look at" 1 "5 of 5 keys got no picture" "cat"
check "no sixth key" test "$(taps)" -eq 5
check "ends the app then too" called xcrun "simctl terminate OURS com.example.sindri"
finish
