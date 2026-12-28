#!/usr/bin/env bash
# Tests for tests/ui-checks/e2e-lib.sh and tests/ui-checks/run-e2e.sh with no Sindri binary: the pid ledger tells a live process from a gone one
# and from a later process with the same pid, wait_until stops at its deadline, a check that misses is counted and the next check still runs,
# BOARD_E2E_FAIL_AT fails one check on purpose, and run-e2e.sh (through scripts/run-test-guard.sh) lists what a command started as gone after it
# ended, also when the command failed and when it ran into the time limit. Linux only (the ledger and the guard read /proc): elsewhere it skips.
# Bounded: a watchdog ends the whole test after 120 s.
set -u
unset TMUX
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
LIB="$DIR/tests/ui-checks/e2e-lib.sh"
RUN="$DIR/tests/ui-checks/run-e2e.sh"
fail=0
check_eq() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
if [ ! -r /proc/self/stat ]; then echo "SUITE SKIPPED: no /proc on this system"; exit 0; fi
W="$(mktemp -d)"
( sleep 120; echo "not ok - the test timed out" >&2; kill -TERM "$$" 2>/dev/null ) </dev/null >/dev/null 2>&1 &
WATCHDOG=$!
export TMPDIR="$W"

# 1. The ledger: a recorded process is left while it lives and gone once it is stopped; a line whose start ticks differ is another process.
out="$(
  source "$LIB"
  OUT="$W/ledger"; mkdir -p "$OUT"; E2E_PIDS="$OUT/pids.txt"; : > "$E2E_PIDS"
  sleep 300 </dev/null >/dev/null 2>&1 &
  pid=$!
  e2e_record "$pid" "a sleep"
  e2e_record "$pid" "a sleep, again"
  echo "lines=$(grep -c . "$E2E_PIDS")"
  if e2e_pids_left > "$OUT/left"; then echo "left=none"; else echo "left=$(cut -d' ' -f2- "$OUT/left")"; fi
  kill "$pid"; wait "$pid" 2>/dev/null
  if e2e_pids_left > "$OUT/left"; then echo "after=none"; else echo "after=some"; fi
  # the shell's own pid with start ticks that are not its own: a later process that got the pid
  echo "$$ 1 a pid that was reused" > "$E2E_PIDS"
  if e2e_pids_left > "$OUT/left"; then echo "reused=none"; else echo "reused=some"; fi
  e2e_record "" "no pid"; e2e_record "abc" "not a pid"; e2e_record 999999999 "no such process"
  echo "bad=$(grep -c . "$E2E_PIDS")"
)"
check_eq "the ledger records a process once, lists it while it lives, drops it when gone and ignores a reused pid" "$(echo "$out" | tr '\n' ' ')" \
  "lines=1 left=a sleep after=none reused=none bad=1 "

# 2. wait_until: true at once, true later, and 1 at the deadline.
out="$(
  source "$LIB"
  wait_until 5 true && echo "now=0"
  n=0; later() { n=$((n + 1)); [ "$n" -ge 3 ]; }
  wait_until 5 later && echo "later=$n"
  s=$(date +%s); wait_until 1 false; echo "never=$? within=$([ $(($(date +%s) - s)) -le 3 ] && echo yes || echo no)"
)"
check_eq "wait_until returns when the condition holds and 1 at its deadline" "$(echo "$out" | tr '\n' ' ')" "now=0 later=3 never=1 within=yes "

# 3. check: a miss is one FAIL line with its reason, the next check still runs, the tally and the exit code follow.
out="$(
  source "$LIB"
  OUT="$W/checks"; mkdir -p "$OUT"; E2E_RESULTS="$OUT/results.txt"; : > "$E2E_RESULTS"
  shot() { :; }   # no app to take a picture of
  good() { return 0; }
  bad() { miss "the card is in 'To Do', not 'Drafts'"; return 1; }
  check c1 "first" good; check c2 "second" bad; check c3 "third" good
  e2e_finish; echo "exit=$?"
)"
check_eq "a failed check is reported with its reason and does not stop the checks after it" "$(echo "$out" | sed 's/ (screenshot [^)]*)//' | tr '\n' ';')" \
  "PASS c1 first;FAIL c2 second: the card is in 'To Do', not 'Drafts';PASS c3 third;2 passed, 0 skipped, 1 failed;exit=1;"
out="$(
  source "$LIB"
  OUT="$W/forced"; mkdir -p "$OUT"; E2E_RESULTS="$OUT/results.txt"; : > "$E2E_RESULTS"
  shot() { :; }
  good() { return 0; }
  BOARD_E2E_FAIL_AT=c2
  check c1 "first" good; check c2 "second" good
  e2e_finish; echo "exit=$?"
)"
check_eq "BOARD_E2E_FAIL_AT fails the named check on purpose" "$(echo "$out" | sed 's/ (screenshot [^)]*)//' | tr '\n' ';')" \
  "PASS c1 first;FAIL c2 second: failed on purpose (BOARD_E2E_FAIL_AT=c2);1 passed, 0 skipped, 1 failed;exit=1;"

out="$(
  source "$LIB"
  OUT="$W/skips"; mkdir -p "$OUT"; E2E_RESULTS="$OUT/results.txt"; : > "$E2E_RESULTS"
  shot() { :; }
  good() { return 0; }
  check c1 "first" good; e2e_skip c2 "second" "not here"
  e2e_finish; echo "exit=$?"
)"
check_eq "a skipped step is counted as skipped, not as passed" "$(echo "$out" | tr '\n' ';')" "PASS c1 first;SKIP c2 second: not here;1 passed, 1 skipped, 0 failed;exit=0;"

# 4. run-e2e.sh with a command of its own: a stand-in check that starts two processes (one with setsid, so it leaves the check's process group and
#    only the guard's token sweep finds it), records them through the lib's snapshot and ends 0, 1 or never. Every recorded process is gone
#    afterwards and the exit code is the run's.
cat > "$W/standin.sh" <<STANDIN
#!/usr/bin/env bash
source "$LIB"
OUT="\$CTXUX_OUT"; E2E_PIDS="\$OUT/pids.txt"; : > "\$E2E_PIDS"
export AW_SINDRI_HOME="\$BOARD_E2E_SCRATCH/standin-home"
mkdir -p "\$AW_SINDRI_HOME"; echo "\$BOARD_E2E_SCRATCH" > "$W/standin-scratch"
setsid sleep 300 </dev/null >/dev/null 2>&1 &
sleep 300 </dev/null >/dev/null 2>&1 &
two() { e2e_snapshot; [ "\$(grep -c 'sleep 300' "\$E2E_PIDS")" -ge 2 ]; }
wait_until 5 two
case "\$1" in pass) exit 0 ;; fail) exit 1 ;; hang) sleep 300 ;; killed) kill -KILL \$\$ ;; esac
STANDIN
run_case() { # $1 mode, $2 timeout: prints "exit=<code> recorded=<n> alive=<n>"
  local log="$W/run-$1.log"
  bash "$RUN" --timeout "$2" --out "$W/out-$1" -- bash "$W/standin.sh" "$1" > "$log" 2>&1
  echo "exit=$? recorded=$(grep -c '^gone \|^ALIVE ' "$log") alive=$(grep -c '^ALIVE ' "$log")"
}
check_eq "a passing run: both processes it started are listed as gone" "$(run_case pass 60)" "exit=0 recorded=2 alive=0"
check_eq "a failing run: exit 1 and nothing left" "$(run_case fail 60)" "exit=1 recorded=2 alive=0"
check_eq "a run that hits the time limit: exit 124 and nothing left" "$(run_case hang 3)" "exit=124 recorded=2 alive=0"

there() { [ -e "$1" ] && echo there || echo gone; }
check_eq "a check killed outright: exit 137, nothing left and its scratch folder removed" \
  "$(run_case killed 60) scratch=$(there "$(cat "$W/standin-scratch")")" "exit=137 recorded=2 alive=0 scratch=gone"
BOARD_E2E_KEEP_HOME=1 run_case pass 60 > /dev/null
KEPT="$(cat "$W/standin-scratch")"
check_eq "BOARD_E2E_KEEP_HOME=1 keeps the scratch folder and its home" "$(there "$KEPT/standin-home")" "there"
# A run removes only the folder it made itself. The out folder of an older run still has a scratch.txt that points at homes a person kept, one of them
# with the marker of the run that made it: the next run in that folder leaves them alone.
mkdir -p "$W/t/old-home-abcdef" "$W/out-reuse/run-1"
printf '%s\n' "$W/t/old-home-abcdef" "$KEPT" "$KEPT/standin-home" > "$W/out-reuse/run-1/scratch.txt"
TMPDIR="$W/t" bash "$RUN" --timeout 60 --out "$W/out-reuse" -- bash "$W/standin.sh" pass > "$W/run-reuse.log" 2>&1
check_eq "a stale scratch.txt in a reused --out folder removes nothing" \
  "$(there "$W/t/old-home-abcdef") $(there "$KEPT/standin-home") own=$(there "$(cat "$W/standin-scratch")")" "there there own=gone"
# The refusals, one by one.
refuses() { # $1 what, $2 dir, $3 token
  check_eq "e2e_scratch_remove refuses $1" "$( (source "$LIB"; e2e_scratch_remove "$2" "$3" 2> /dev/null); echo "exit=$?") $(there "${4:-$2}")" "exit=1 there"
}
TOKEN="$(cat "$KEPT/.board-e2e-run")"
mkdir -p "$W/t/plain"; echo keep > "$W/t/plain/file"
ln -s "$KEPT" "$W/t/link"
mkdir -p "$W/t/linked-marker"; ln -s "$KEPT/.board-e2e-run" "$W/t/linked-marker/.board-e2e-run"
refuses "a folder without the marker" "$W/t/plain" "$TOKEN"
refuses "a folder of another run (another token)" "$KEPT" "not-its-token"
refuses "an empty token, also where the marker is missing" "$W/t/plain" ""
refuses "a link to a folder with the right marker" "$W/t/link" "$TOKEN" "$KEPT/standin-home"
refuses "a marker that is a link" "$W/t/linked-marker" "$TOKEN"
refuses "an empty path" "" "$TOKEN" "$KEPT"
check_eq "e2e_scratch_remove takes the folder whose marker holds the token" "$( (source "$LIB"; e2e_scratch_remove "$KEPT" "$TOKEN"); there "$KEPT")" "gone"
check_eq "a check killed while KEEP_HOME is off left no scratch folder in the temp root" "$(find "$W/t" -maxdepth 1 -name 'board-e2e-scratch-*' | wc -l)" "0"
# A process that this test owns, not the run (so the guard can't sweep it), in the run's ledger: it outlived the run.
sleep 300 </dev/null >/dev/null 2>&1 &
OUTLIVES=$!
cat > "$W/outlived.sh" <<OUTLIVED
#!/usr/bin/env bash
source "$LIB"
E2E_PIDS="\$CTXUX_OUT/pids.txt"; : > "\$E2E_PIDS"
e2e_record $OUTLIVES "a process that outlives the run"
OUTLIVED
bash "$RUN" --timeout 60 --out "$W/out-alive" -- bash "$W/outlived.sh" > "$W/run-alive.log" 2>&1
check_eq "a recorded process that outlived its run is ALIVE and the exit is 3" "exit=$? $(grep '^ALIVE ' "$W/run-alive.log")" "exit=3 ALIVE $OUTLIVES a process that outlives the run"
kill "$OUTLIVES" 2>/dev/null; wait "$OUTLIVES" 2>/dev/null

# 4b. The stub CLIs: first on PATH, they record the call and fail; only the three known probes pass, and a missing one or a new one is named.
out="$(
  source "$LIB"
  OUT="$W/stub clis"; mkdir -p "$OUT"
  e2e_stub_clis || echo "no stubs"
  codex debug models; echo "codex=$?"; cursor-agent --list-models
  e2e_cli_calls_ok; echo "missing=$?"
  env -i PATH="$PATH" agy models
  e2e_cli_calls_ok; echo "known=$?"
  claude -p "hello
there"; gh api user
  e2e_cli_calls_ok; echo "extra=$?"
)"
check_eq "the stub CLIs record every call, and only the known probes are accepted" "$(echo "$out" | tr '\n' ';')" \
  "codex=1;never reached the stub: agy models;missing=1;known=0;unexpected: claude -p hello there;unexpected: gh api user;extra=1;"

# The fixture's stubs stand ahead of the check's on serve's PATH: what they record counts too.
out="$(
  source "$LIB"
  OUT="$W/fixture record"; export AW_SINDRI_HOME="$W/fixture home"; mkdir -p "$OUT" "$AW_SINDRI_HOME/ui-fixture-agents"
  : > "$OUT/cli-calls.txt"
  printf '%s\n' "$E2E_KNOWN_CLI_CALLS" > "$AW_SINDRI_HOME/ui-fixture-agents/calls.txt"
  e2e_cli_calls_ok; echo "known=$?"
  echo "claude -p late" >> "$AW_SINDRI_HOME/ui-fixture-agents/calls.txt"
  e2e_cli_calls_ok; echo "extra=$?"
)"
check_eq "the probes and calls that reached the fixture's stubs are counted" "$(echo "$out" | tr '\n' ';')" \
  "known=0;unexpected: claude -p late;extra=1;"

# 5. Usage errors exit 2 and start nothing.
bash "$RUN" --runs 0 > /dev/null 2>&1; check_eq "--runs 0 is a usage error" "$?" "2"
bash "$RUN" --timeout soon > /dev/null 2>&1; check_eq "a timeout that is not a number is a usage error" "$?" "2"
bash "$RUN" --nope > /dev/null 2>&1; check_eq "an unknown option is a usage error" "$?" "2"
SINDRI="$W/no-such-sindri" bash "$RUN" --out "$W/out-nobin" > "$W/nobin.log" 2>&1; check_eq "a missing binary exits 2 before anything starts" "$? $(grep -c 'no binary at' "$W/nobin.log")" "2 1"

# 6. phone-e2e.sh names a missing program and exits 4, and starts nothing: a state folder without the Temporal program is enough to miss one.
PHONE="$DIR/tests/ui-checks/phone-e2e.sh"
bash "$PHONE" --nope > /dev/null 2>&1; check_eq "phone-e2e.sh: an unknown option is a usage error" "$?" "2"
AW_STATE_DIR="$W/no-state" bash "$PHONE" --out "$W/out-phone" > "$W/phone.log" 2>&1
check_eq "phone-e2e.sh: a missing program is named, exit 4" "$? $(grep -c 'missing: temporal' "$W/phone.log") $([ -e "$W/out-phone" ] && echo started || echo nothing)" "4 1 nothing"

kill "$WATCHDOG" 2>/dev/null
rm -rf -- "$W"
[ "$fail" = 0 ] && echo "ALL PASSED" || echo "FAILURES"
exit "$fail"
