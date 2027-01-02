#!/usr/bin/env bash
# skills/_shared/sim-session.sh, called the way the iOS skills call it (#7656): `open` in one Bash call and `close` in a later one, with the
# agent session as owner of the lock that scripts/ios-sim.sh and the Mac box take. Stub Mac tools, no Xcode, no simulator.
# Run: bash scripts/tests/sim-session.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the script under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"
unset AW_STATE_DIR AW_IOS_SIM_LOCK_HELD AW_IOS_SIM_LOCK_TIMEOUT
T="$(cd "$(mktemp -d)" && pwd -P)"; other=""; trap '[ -z "$other" ] || kill "$other" 2>/dev/null; rm -rf "$T"' EXIT
mac_stubs "$T/mac"; F=$MAC/fake
ln -s "$ROOT" "$T/toolkit"   # skills reach it through the toolkit link
LOCK=$(HOME="$MAC/home" aw_sim_lock)
export SKILL_LOCK_TIMEOUT=0
session() { mac_run "$MAC_BASH" "$T/toolkit/skills/_shared/sim-session.sh" "$@"; }
none_left() { ! grep -q Booted "$F/devices.json" && [ ! -e "$LOCK" ] && [ ! -e "$LOCK.booted" ]; }
sleep 300 & other=$!   # another live session

echo "== open in one call, close in a later one"
session open $$ "iPhone 18"; expect "open names the simulator on its last line" 0 "NEW-PLAIN	iPhone 18"
check "the lock is the shared one and the session owns it" test "$(cat "$LOCK/pid")" = $$; check "the simulator is open" grep -q Booted "$F/devices.json"
calls_reset; session open $$ "iPhone 18"; expect "the same session may open it again" 0 "NEW-PLAIN	iPhone 18"; check_not "which does not restart it" called xcrun "simctl shutdown"
session open $$ NEW-PRO; expect "another one, by its udid, replaces it" 0 "NEW-PRO	iPhone 18 Pro"; check "one is open" test "$(grep -c Booted "$F/devices.json")" = 1
session open "$other"; expect "another session waits, then gives up" 75 "$LOCK"; check "and changes nothing" test "$(cat "$LOCK/pid")" = $$
session close "$other"; expect "nor can it close this one" 0 "not"; check "which stays open" grep -q Booted "$F/devices.json"
session close $$; expect "close" 0; check "nothing is left open or locked" none_left
session close $$; expect "a second close is fine" 0

echo "== when it can't open one"
session open $$ "iPhone 3"; expect "no such simulator: the ones here are listed" 1 "iPhone 18 Pro Max"; check "the lock is free" none_left
set_state NEW-PRO Booted; session open $$ "iPhone 18"; expect "another one is open: its name and how to close it" 75 "xcrun simctl shutdown NEW-PRO"; check "the lock is free" test ! -e "$LOCK"
session open $$; expect "the open one is used when none is named" 0 "NEW-PRO"; session close $$; check "and stays open after close" grep -q Booted "$F/devices.json"; set_state NEW-PRO Shutdown
set_state NEW-PLAIN Booted; mkdir -p "$LOCK"; echo 99999999 >"$LOCK/pid"; echo NEW-PLAIN >"$LOCK.booted"
session open $$ NEW-PRO; expect "a session that ended without close: the next one goes on" 0; check "after closing what it left" called xcrun "simctl shutdown NEW-PLAIN"; session close $$
touch "$F/boot-hangs"; calls_reset
env HOME="$MAC/home" PATH="$MAC/bin:$PATH" "$MAC_BASH" "$ROOT/skills/_shared/sim-session.sh" open $$ >"$T/out" 2>&1 </dev/null & pid=$!
until_true grep -q Booted "$F/devices.json"; kill -TERM $pid; wait $pid; CODE=$?; OUT=$(cat "$T/out")
expect "a call that is stopped while it starts" 143; check "closes it" none_left; rm "$F/boot-hangs"
for bad in "" "open" "open 12x" "open 99999999" "shut $$"; do
  # shellcheck disable=SC2086
  session $bad; expect "usage: '$bad'" 2
done

echo "== the skills use it"
OUT=$(grep -rnE 'LOCK_NAME=ios-sim|\.ios-sim\.lock' "$ROOT/skills" --include='*.md' --include='*.sh'); check "no skill takes the old lock" test -z "$OUT"
for f in _shared/sim-bootstrap.md verify-app/references/ios.md design-verify/references/ios.md design-mockup-ios/SKILL.md; do
  # shellcheck disable=SC2016  # the text of the skill
  for verb in open close; do check "$f: $verb" grep -qF 'sim-session.sh" '$verb' "$PPID"' "$ROOT/skills/$f"; done
done
finish
