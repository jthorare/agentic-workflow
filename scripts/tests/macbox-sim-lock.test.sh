#!/usr/bin/env bash
# scripts/mac/job.sh (the Mac box) and the one simulator a Mac may run (#7656): a job waits for the lock that scripts/ios-sim.sh holds, closes
# its simulator after a good end, a failure and a signal, and a busy simulator only delays the job. Stub Mac tools, no Xcode, no GitHub.
# Run: bash scripts/tests/macbox-sim-lock.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the scripts under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"   # the project's path has one home
unset AW_STATE_DIR AW_IOS_SIM_LOCK_HELD AW_IOS_SIM_LOCK_TIMEOUT
T="$(cd "$(mktemp -d)" && pwd -P)"; trap 'rm -rf "$T"' EXIT
mac_stubs "$T/mac"; F=$MAC/fake; H=$MAC/home; B=$H/.aw-macbox; P=$IOS_PROJECT_DEFAULT
LOCK=$(HOME="$MAC/home" aw_sim_lock)
sed 's/^ "com.apple.CoreSimulator.SimRuntime.iOS-27-0":\[/&{"name":"aw-macbox","udid":"BOX-SIM","state":"Shutdown","isAvailable":true},/' "$F/devices.json" >"$F/d" && mv "$F/d" "$F/devices.json"

# "GitHub": a bare repo with main only; the box runs main, which needs no issue
G="$T/gh.git"; W="$T/work"; git init -q --bare "$G"; git init -q -b main "$W"
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.com GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.com
mkdir -p "$W/$(dirname "$P")"; echo '{"sdk":{"version":"10.0.403"}}' >"$W/global.json"; echo '<Project/>' >"$W/$P"
git -C "$W" add -A; git -C "$W" commit -qm one; git -C "$W" push -q "$G" main
echo "url.$G.insteadOf=https://github.com/acme/app.git" >"$F/insteadof"
mac_run "$MAC_BASH" "$ROOT/scripts/mac/macbox.sh" install; expect "install" 0
printf '%s\n' REPO=acme/app ALLOWED_AUTHORS=owner TEST_PROJECTS= SETTLE_SECONDS=0 SCREENS=home >>"$B/config"

# the installed copy, as launchd runs it: it has no repo around it
job() { env HOME="$MAC/home" PATH="$MAC/bin:$PATH" "$MAC_BASH" "$B/bin/job.sh" 0 >"$T/job.out" 2>&1 </dev/null; }
fresh() { rm -rf "$B/runs"; calls_reset; }
verdict() { cat "$B"/runs/*/verdict 2>/dev/null; }
none_left() { ! grep -q Booted "$F/devices.json" && [ ! -e "$LOCK" ] && [ ! -e "$LOCK.booted" ]; }
ev_has() { grep -qF -- "$1" "$B/events.log" 2>/dev/null; }

echo "== a job takes the lock and gives it back"
fresh; job; CODE=$?; OUT=$(cat "$T/job.out"); expect "a job ends well" 0; check "and passes" test "$(verdict)" = pass
check "nothing is left open or locked" none_left
echo 1 >"$F/launch.exit"; fresh; job; check "an app that does not open fails the job" test "$(verdict)" = fail; check "closes the simulator too" none_left; rm "$F/launch.exit"

echo "== a run of scripts/ios-sim.sh has the simulator"
fresh; mkdir -p "$LOCK"; echo $$ >"$LOCK/pid"; echo NEW-PRO >"$LOCK.booted"; set_state NEW-PRO Booted
job & one=$!; check "the job builds and then waits for the lock" until_true grep -q "waiting on lock: $LOCK" "$T/job.out"
sleep 1.5; check_not "it opens nothing meanwhile" called xcrun "simctl bootstatus"; check_not "and closes nothing" called xcrun "simctl shutdown NEW-PRO"
set_state NEW-PRO Shutdown; rm "$LOCK.booted" "$LOCK/pid"; rmdir "$LOCK"
wait $one; check "then it goes on" test "$(verdict)" = pass; check "and leaves nothing" none_left
fresh; mkdir -p "$LOCK"; echo $$ >"$LOCK/pid"
AW_IOS_SIM_LOCK_TIMEOUT=0 job; CODE=$?; OUT=$(cat "$T/job.out"); expect "a lock that stays busy: the job waits for the next pass" 4
check "the events name the lock" ev_has "$LOCK"; check "no verdict, so the box does not pause" test -z "$(verdict)"; check "the other run keeps its lock" test "$(cat "$LOCK/pid")" = $$
rm "$LOCK/pid"; rmdir "$LOCK"; calls_reset; job; check "the next pass finishes it" test "$(verdict)" = pass; check_not "without a second build" grep -q "^build " "$MAC/calls/dotnet"

echo "== a simulator somebody left open"
fresh; set_state NEW-PRO Booted; job; CODE=$?; OUT=$(cat "$T/job.out"); expect "it stays open and the job waits" 4
check "the events say how to close it" ev_has "xcrun simctl shutdown NEW-PRO"; check_not "no second one opens" called xcrun "simctl bootstatus"; check "the lock is free" test ! -e "$LOCK"
set_state NEW-PRO Shutdown
fresh; set_state NEW-PRO Booted; mkdir -p "$LOCK"; echo 99999999 >"$LOCK/pid"; echo NEW-PRO >"$LOCK.booted"; job
check "one of a run that was killed is closed first" test "$(verdict)" = pass; check "then nothing is left" none_left

echo "== a signal ends the job"
touch "$F/boot-hangs"
for how in TERM INT; do
  fresh
  # bash can't trap INT in a job it was started to ignore it in
  env HOME="$MAC/home" PATH="$MAC/bin:$PATH" python3 -I -c 'import os, signal, sys; signal.signal(signal.SIGINT, signal.SIG_DFL); os.execvp(sys.argv[1], sys.argv[1:])' \
    "$MAC_BASH" "$B/bin/job.sh" 0 >"$T/job.out" 2>&1 </dev/null & pid=$!
  until_true called xcrun "simctl bootstatus BOX-SIM"; until_true grep -q Booted "$F/devices.json"; kill -$how $pid; wait $pid; code=$?
  check "$how while the simulator starts ends it with 143" test $code = 143; check "and closes the simulator" none_left
done; rm "$F/boot-hangs"
finish
