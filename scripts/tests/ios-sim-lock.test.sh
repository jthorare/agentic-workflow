#!/usr/bin/env bash
# scripts/ios-sim.sh against stub Mac tools: one simulator at a time (the second run waits), and the simulator it opened is closed
# after a good end, a failure, a signal and a kill, unless --keep asks for it. No Xcode, no simulator, no real dotnet.
# Run: bash scripts/tests/ios-sim-lock.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the script under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"   # the project's path has one home
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
mac_stubs "$T/mac"
F=$MAC/fake

# a repo with the scripts and a phone project
R="$T/re po"; P=$IOS_PROJECT_DEFAULT
mkdir -p "$R/scripts" "$R/$(dirname "$P")"; cp "$ROOT/scripts/ios-sim.sh" "$R/scripts/" 2>/dev/null; cp -R "$ROOT/scripts/mac" "$R/scripts/"
mkdir -p "$R/config"; cp -R "$ROOT/config/lib" "$R/config/"; unset AW_STATE_DIR AW_IOS_SIM_LOCK_HELD AW_IOS_SIM_LOCK_TIMEOUT
echo '{"sdk":{"version":"10.0.403"}}' >"$R/global.json"; echo '<Project/>' >"$R/$P"
set_state() { sed 's/\("udid":"'"$1"'"[^}]*"state":"\)[^"]*/\1'"$2/" "$F/devices.json" >"$T/d.json" && cp "$T/d.json" "$F/devices.json"; }
LOCK=$(HOME="$MAC/home" aw_sim_lock)
sim() { mac_run "$MAC_BASH" "$R/scripts/ios-sim.sh" "$@"; }

echo "== one simulator at a time"
opens() { grep -oE "simctl (bootstatus|shutdown) [A-Z0-9-]+" "$MAC/calls/xcrun" | cut -d' ' -f2,3 | tr '\n' ' '; }
until_true() { local i=0; until "$@"; do i=$((i + 1)); [ $i -lt 600 ] || return 1; sleep 0.1; done; }
start() { env HOME="$MAC/home" PATH="$MAC/bin:$PATH" "$MAC_BASH" "$R/scripts/ios-sim.sh" "$@" >"$T/$NAME.out" 2>&1 </dev/null & }
none_left() { ! grep -q Booted "$F/devices.json" && [ ! -e "$LOCK" ] && [ ! -e "$LOCK.booted" ]; }
calls_reset; touch "$F/install-waits"
NAME=first start --device "iPhone 18"; one=$!; check "the first run opens its simulator" until_true called xcrun "simctl install NEW-PLAIN"
NAME=second start --device "iPhone 18 Pro"; two=$!; check "a second run says it waits" until_true grep -q "waiting on lock: $LOCK" "$T/second.out"
sleep 1.5; check_not "and opens nothing while the first has one" called xcrun "simctl bootstatus NEW-PRO"
rm "$F/install-waits"; wait $one; check "the first ends well" test $? = 0; wait $two; check "the second ends well, after it" test $? = 0
OUT=$(opens); check "never two open: $OUT" test "$OUT" = "bootstatus NEW-PLAIN shutdown NEW-PLAIN bootstatus NEW-PRO shutdown NEW-PRO "
check "nothing is left open or locked" none_left
mkdir -p "$LOCK"; echo $$ >"$LOCK/pid"; calls_reset
AW_IOS_SIM_LOCK_TIMEOUT=0 sim; expect "a lock that stays busy" 75 "$LOCK"; check_not "opens nothing" called xcrun "simctl bootstatus"
check "and the other run keeps its lock" test "$(cat "$LOCK/pid")" = $$
AW_IOS_SIM_LOCK_HELD=1 sim --install; expect "with the caller's lock it does not wait" 0; check_not "and leaves the simulator to the caller" called xcrun "simctl shutdown NEW-PRO"
set_state NEW-PRO Shutdown; rm "$LOCK/pid" "$LOCK.booted"; rmdir "$LOCK"

echo "== the simulator is closed again"
for how in "INT 130" "TERM 143" "HUP 129"; do
  calls_reset; touch "$F/boot-hangs"; NAME=cut
  # bash can't trap a signal it was started to ignore: INT for a job in the background, HUP under nohup
  env HOME="$MAC/home" PATH="$MAC/bin:$PATH" python3 -I -c 'import os, signal, sys; [signal.signal(s, signal.SIG_DFL) for s in (signal.SIGINT, signal.SIGHUP)]; os.execvp(sys.argv[1], sys.argv[1:])' \
    "$MAC_BASH" "$R/scripts/ios-sim.sh" >"$T/cut.out" 2>&1 </dev/null & pid=$!
  until_true called xcrun "simctl bootstatus NEW-PRO"; kill -"${how% *}" $pid; wait $pid; code=$?
  check "${how% *} while it starts ends the run with ${how#* }" test $code = "${how#* }"; check "and closes the simulator" none_left
done; rm "$F/boot-hangs"
echo 1 >"$F/install.exit"; sim; expect "an app the simulator refuses" 1 "refused the app"; check "closes it too" none_left; rm "$F/install.exit"
set_state NEW-PRO Booted; calls_reset; sim; expect "a simulator that was open before" 0; check_not "stays open" called xcrun "simctl shutdown"
calls_reset; sim --device "iPhone 18"; expect "another open simulator is named, with the command that closes it" 75 "iPhone 18 Pro" "xcrun simctl shutdown NEW-PRO"
check_not "and no second one opens" called xcrun "simctl bootstatus"; set_state NEW-PRO Shutdown
calls_reset; sim --keep; expect "--keep leaves it open and says how to close it" 0 "xcrun simctl shutdown NEW-PRO"
check_not "so it is not closed" called xcrun "simctl shutdown"; check "and the lock is free" test ! -e "$LOCK"
sim; check "nor by the next run" grep -q Booted "$F/devices.json"; set_state NEW-PRO Shutdown
set_state NEW-PLAIN Booted; mkdir -p "$LOCK"; echo 99999999 >"$LOCK/pid"; echo NEW-PLAIN >"$LOCK.booted"; calls_reset
sim --device "iPhone 18 Pro"; expect "a run that was killed: the next one goes on" 0; OUT=$(opens); check "after closing what it left: $OUT" test "$OUT" = "shutdown NEW-PLAIN bootstatus NEW-PRO shutdown NEW-PRO "
# at a terminal it stays open until Return, or a signal
cat >"$T/tty.py" <<'PY'
import os, pty, select, signal, sys, time
pid, fd = pty.fork()
if pid == 0: os.execvp(sys.argv[2], sys.argv[2:])
said = b""
while b"Press Return" not in said:
    try: more = os.read(fd, 4096)
    except OSError: more = b""
    if not more: sys.exit("ended without asking: " + said.decode())
    said += more
time.sleep(0.5)
print("still open" if "Booted" in open(os.environ["DEVICES"]).read() else "closed early")
if sys.argv[1] == "return": os.write(fd, b"\n")
elif sys.argv[1] == "ctrl-c": os.write(fd, b"\x03")
else: os.kill(pid, signal.SIGTERM)
end = time.time() + 60
while time.time() < end:
    done, status = os.waitpid(pid, os.WNOHANG)
    if done: print("exit", os.waitstatus_to_exitcode(status)); break
    # a process on macOS does not end before its last words to a terminal are read
    if select.select([fd], [], [], 0.1)[0]:
        try: os.read(fd, 4096)
        except OSError: time.sleep(0.1)
else: os.kill(pid, signal.SIGKILL); print("hung")
PY
for how in "return 0" "ctrl-c 130" "term 143"; do
  DEVICES="$F/devices.json" mac_run python3 -I "$T/tty.py" "${how% *}" "$MAC_BASH" "$R/scripts/ios-sim.sh"
  expect "at a terminal it waits for ${how% *}" 0 "still open" "exit ${how#* }"; check "then closes" none_left
done
finish
