#!/usr/bin/env bash
# locked.sh <command...>: run one test, ui-evidence or install run under the QA-stack lock (one holder) and one slot of the
# box-wide heavy-job lock (AW_HEAVY_SLOTS, default 2). A busy lock is queueing, not a result: the run waits.
#
# ui-evidence and `bugfix-state run-ui` take both locks inside ui-evidence, so they run with AW_QA_STACK_LOCK_HELD=1 and
# AW_HEAVY_LOCK_HELD=1: the binary then uses the locks this shell holds instead of waiting for them.
#
# While it waits it prints a note every AW_QA_WAIT_NOTE_SECONDS (60) and, inside a Sindri launch, keeps
# $AW_SINDRI_HOME/launches/<launch>.lock-wait ('<since epoch seconds> <qa-stack|heavy-job>') fresh for the board card.
#
# Exit codes. Only the command's own status means the command ran:
#   73   the same command from the same directory is already queued or running; this one did not run
#   75   no lock within AW_QA_WAIT_SECONDS (5400); the command did not run
#   129 / 130 / 143   cancelled (HUP / INT / TERM) while queued; the command did not run
#   else the command's own exit status
#
# Bash only (config/lib/locks.sh breaks when sourced from zsh): call it as `bash locked.sh ...`.
set -uo pipefail
[ "$#" -ge 1 ] || { echo "usage: locked.sh <command...>" >&2; exit 2; }
. "$(cd "$(dirname "$0")" && pwd)/../../../config/lib/locks.sh" || exit 2

state="${AW_STATE_DIR:-$HOME/.agentic-workflow}"
sl="${AW_QA_STACK_LOCK:-$state/locks/qa-stack.lock}"
hl="${AW_HEAVY_JOB_LOCK:-$state/locks/heavy-job.lock}"
deadline="${AW_QA_WAIT_SECONDS:-5400}"
note="${AW_QA_WAIT_NOTE_SECONDS:-60}"
case $deadline in ''|*[!0-9]*) deadline=5400 ;; esac
case $note in ''|*[!0-9]*|0) note=60 ;; esac
key="$(printf '%s\n' "$PWD" "$@" | cksum | tr ' ' '-')"
same="$state/locks/qa-wait/$key"
mkdir -p "$(dirname "$sl")" "$(dirname "$hl")" "$(dirname "$same")"

wait_file=""
if [ -n "${AW_SINDRI_LAUNCH:-}" ] && [ -n "${AW_SINDRI_HOME:-}" ]; then
  wait_file="$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.lock-wait"
fi
ticker=""
phase=""
started="$(date +%s)"

stop_ticker() {
  [ -z "$ticker" ] || { kill "$ticker" 2>/dev/null; wait "$ticker" 2>/dev/null; }
  ticker=""
  [ -z "$wait_file" ] || rm -f "$wait_file" 2>/dev/null
}

# tick <lock>: the waiting heartbeat. It ends with this shell, even one that was SIGKILLed.
tick() {
  local n=0
  while kill -0 $$ 2>/dev/null; do
    [ -z "$wait_file" ] || [ $((n % 5)) -ne 0 ] || printf '%s %s\n' "$started" "$1" 2>/dev/null > "$wait_file"
    [ "$n" -eq 0 ] || [ $((n % note)) -ne 0 ] || echo "locked: still queued for the $1 lock after $(($(date +%s) - started))s" >&2
    sleep 1
    n=$((n + 1))
  done
}

queued() {
  stop_ticker
  phase="$1"
  tick "$1" >/dev/null &
  ticker=$!
}

# Free what this shell holds, found by the pid it wrote, so a signal between a take and the next line leaks nothing.
release_mine() {
  local dir
  for dir in "$hl" "$hl".[0-9]* "$sl" "$same"; do
    [ "$(cat "$dir/pid" 2>/dev/null)" != "$$" ] || release_lock "$dir"
  done
}

cancelled() {
  echo "locked: cancelled after $(($(date +%s) - started))s queued${phase:+ for the $phase lock}; the command did not run" >&2
  exit "$1"
}

expired() {
  echo "locked: the $phase lock stayed busy for ${deadline}s (AW_QA_WAIT_SECONDS); the command did not run" >&2
  exit 75
}

trap 'stop_ticker; [ -z "${slot_out:-}" ] || rm -f "$slot_out"; release_mine' EXIT
trap 'cancelled 129' HUP
trap 'cancelled 130' INT
trap 'cancelled 143' TERM

if ! _lock_take "$same" && ! { _lock_reclaim_dead "$same" && _lock_take "$same"; }; then
  echo "locked: this command is already queued or running from $PWD (pid $(cat "$same/pid" 2>/dev/null)); wait for that run, the command did not run" >&2
  exit 73
fi

# A free lock is taken without a wait file or a ticker: nothing is queued.
if ! _lock_take "$sl"; then
  queued qa-stack
  acquire_lock "$sl" "$deadline" || expired
fi
# Not in $(...): a subshell would hold back the signal traps until the wait ends.
slot_out="$same.slot"
if ! acquire_any_lock "$hl" "${AW_HEAVY_SLOTS:-2}" 0 > "$slot_out" 2>/dev/null; then
  queued heavy-job
  left=$((deadline - ($(date +%s) - started)))
  [ "$left" -gt 0 ] || left=0
  acquire_any_lock "$hl" "${AW_HEAVY_SLOTS:-2}" "$left" > "$slot_out" || expired
fi
rm -f "$slot_out"
stop_ticker
[ -z "$phase" ] || echo "locked: acquired after $(($(date +%s) - started))s; running the command" >&2

case "${1##*/} ${2:-}" in
  "ui-evidence "* | "bugfix-state run-ui") export AW_QA_STACK_LOCK_HELD=1 AW_HEAVY_LOCK_HELD=1 ;;
esac

# The command gets the shell's default signal handling back.
trap - HUP INT TERM
"$@"
