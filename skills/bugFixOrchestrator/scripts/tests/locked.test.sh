#!/usr/bin/env bash
# /bugFixOrchestrator's `locked`, taken from SKILL.md's Setup block, against a synthetic lock holder in a temp state
# dir: a busy lock queues the run (it starts once when the holder releases), and a deadline, a cancel, a duplicate and a
# failed command each end differently. No real lock is read or written.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../../.." && pwd)"
SKILL="$ROOT/skills/bugFixOrchestrator/SKILL.md"
T="$(mktemp -d)"
holder=""
trap 'kill $holder 2>/dev/null; wait $holder 2>/dev/null; rm -rf "$T"' EXIT
fail=0
check() { if eval "$2"; then echo "ok: $1"; else echo "FAIL: $1"; fail=1; fi; }

export TK="$ROOT" AW_STATE_DIR="$T/state" AW_HEAVY_SLOTS=1 AW_SINDRI_HOME="$T/sindri" AW_SINDRI_LAUNCH="LCH-test"
unset AW_QA_STACK_LOCK AW_HEAVY_JOB_LOCK AW_HEAVY_PRIORITY AW_QA_WAIT_SECONDS AW_QA_WAIT_NOTE_SECONDS
QA="$AW_STATE_DIR/locks/qa-stack.lock"
HEAVY="$AW_STATE_DIR/locks/heavy-job.lock"
WAIT="$AW_SINDRI_HOME/launches/LCH-test.lock-wait"
mkdir -p "$AW_STATE_DIR/locks" "$AW_SINDRI_HOME/launches" "$T/fake"

eval "$(awk '/^locked\(\)/ {print; if (/}$/) exit; f = 1; next} f {print} f && /^}/ {exit}' "$SKILL")"
declare -F locked >/dev/null || { echo "FAIL: no locked function in $SKILL"; exit 1; }

sleep 600 & holder=$!
hold() { mkdir "$1" && echo "$holder" > "$1/pid"; }
drop() { rm -f "$1/pid"; rmdir "$1"; }
runs() { if [ -f "$T/runs" ]; then wc -l < "$T/runs" | tr -d ' '; else echo 0; fi; }
# until_true <condition>: up to 20 s of real time.
until_true() { local i; for i in $(seq 1 200); do eval "$1" && return 0; /bin/sleep 0.1; done; return 1; }

# Fake time: `sleep` returns at once, and the holder lets go after 400 of those "seconds" (past the old 120 s limit,
# whichever of the two shells that sleep counts them).
cat > "$T/fake/sleep" <<FAKE
#!/bin/sh
echo . >> "$T/ticks"
[ "\$(wc -l < "$T/ticks")" -ge 400 ] && rm -f "$QA/pid" && rmdir "$QA" 2>/dev/null
/bin/sleep 0.002
FAKE
chmod +x "$T/fake/sleep"

rm -f "$T/runs" "$T/ticks"; hold "$QA"
PATH="$T/fake:$PATH" locked sh -c "echo ran >> '$T/runs'" 2>"$T/err"; rc=$?
check "a check queued past 120s runs once the holder releases (rc=$rc)" '[ "$rc" = 0 ] && [ "$(runs)" = 1 ]'
check "both locks and the wait file are freed" '[ ! -e "$QA" ] && [ ! -e "$HEAVY" ] && [ ! -e "$WAIT" ]'
[ -e "$QA" ] && drop "$QA"

rm -f "$T/runs" "$T/ticks"; hold "$QA"
PATH="$T/fake:$PATH" locked sh -c "echo ran >> '$T/runs'; exit 7" 2>"$T/err"; rc=$?
check "a failed check after a wait keeps its own exit status (rc=$rc)" '[ "$rc" = 7 ] && [ "$(runs)" = 1 ] && ! grep -q "did not run" "$T/err"'
[ -e "$QA" ] && drop "$QA"

rm -f "$T/runs"; hold "$QA"
AW_QA_WAIT_SECONDS=2 locked sh -c "echo ran >> '$T/runs'" 2>"$T/err"; rc=$?
check "a real deadline exits 75 and says the check did not run (rc=$rc)" '[ "$rc" = 75 ] && [ "$(runs)" = 0 ] && grep -q "did not run" "$T/err"'
check "the holder keeps its lock and no wait file is left" '[ "$(cat "$QA/pid")" = "$holder" ] && [ ! -e "$WAIT" ]'

# Cancel, heartbeat and duplicate, all while queued behind the same holder.
rm -f "$T/runs"
AW_QA_WAIT_NOTE_SECONDS=1 bash "$ROOT/skills/bugFixOrchestrator/scripts/locked.sh" sh -c "echo ran >> '$T/runs'" 2>"$T/err" &
waiter=$!
check "a queued run writes its wait file" 'until_true "[ -s \"$WAIT\" ]" && grep -Eq "^[0-9]+ qa-stack$" "$WAIT"'
rm -f "$WAIT"
check "the wait file is written again (the waiting heartbeat)" 'until_true "[ -s \"$WAIT\" ]"'
check "a queued run prints its elapsed time" 'until_true "grep -Eq \"still queued for the qa-stack lock after [0-9]+s\" \"$T/err\""'
locked sh -c "echo ran >> '$T/runs'" 2>"$T/dup"; rc=$?
check "the same command queued twice is refused (rc=$rc)" '[ "$rc" = 73 ] && grep -q "already queued" "$T/dup"'
kill -TERM "$waiter" 2>/dev/null; wait "$waiter"; rc=$?
check "a cancelled wait exits 143 and says the check did not run (rc=$rc)" '[ "$rc" = 143 ] && grep -q "cancelled.*did not run" "$T/err"'
check "a cancel leaves the holder's lock, no wait file and no queue entry" '[ "$(cat "$QA/pid")" = "$holder" ] && [ ! -e "$WAIT" ] && [ -z "$(ls "$AW_STATE_DIR/locks/qa-wait")" ] && [ "$(runs)" = 0 ]'
drop "$QA"

# The commands that lock for themselves are told the locks are held; any other command is not.
printf '#!/bin/sh\necho "${AW_QA_STACK_LOCK_HELD:-0}${AW_HEAVY_LOCK_HELD:-0}" > "%s/held"\n' "$T" > "$T/fake/bugfix-state"
cp "$T/fake/bugfix-state" "$T/fake/ui-evidence"; chmod +x "$T/fake/bugfix-state" "$T/fake/ui-evidence"
unset AW_QA_STACK_LOCK_HELD AW_HEAVY_LOCK_HELD
for c in "bugfix-state run-ui:11" "ui-evidence run:11" "bugfix-state run-test:00"; do
  read -r bin verb <<< "${c%:*}"; locked "$T/fake/$bin" "$verb"
  check "'${c%:*}' sees held=${c#*:}" '[ "$(cat "$T/held")" = "${c#*:}" ]'
done

rm -f "$T/runs"; hold "$HEAVY"
locked sh -c "echo ran >> '$T/runs'" 2>"$T/err" &
waiter=$!
check "a busy heavy-job slot is its own wait" 'until_true "grep -q heavy-job \"$WAIT\" 2>/dev/null"'
drop "$HEAVY"; wait "$waiter"; rc=$?
check "it runs once when the slot frees (rc=$rc)" '[ "$rc" = 0 ] && [ "$(runs)" = 1 ] && [ ! -e "$QA" ] && [ ! -e "$HEAVY" ]'

exit "$fail"
