#!/usr/bin/env bash
# skills/_shared/sim-session.sh: the iOS skills' hold on the one simulator a Mac may run (#7656). Run it, never source it.
#
#   bash sim-session.sh open "$PPID" [NAME|UDID]   wait for the lock, open that simulator; the last line is "udid<TAB>name"
#   bash sim-session.sh close "$PPID"              close the simulator that open started, give the lock back
#
# The lock is the one of scripts/ios-sim.sh, ui-evidence ios-run and the Mac box (aw_sim_lock in scripts/mac/common.sh). An agent runs each
# Bash call in a new shell, so its session owns the lock: $PPID of the call's shell. When the session ends without close, the next run on
# this Mac takes the lock over and closes the simulator. A lead and its subagents are one session. Without a name, open takes the one
# aw_sim_pick chooses. A simulator that was open before stays open. SKILL_LOCK_TIMEOUT: seconds to wait for the lock (120).
# Exit: 0 done, 1 no such simulator or it did not start, 2 usage, 75 another run has the simulator. Runs on bash 3.2.
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
# shellcheck source=scripts/mac/common.sh
. "$ROOT/scripts/mac/common.sh"
# shellcheck source=config/lib/locks.sh
. "$ROOT/config/lib/locks.sh"

usage() { sed -n '4,5p' "$0" | sed 's/^# *//' >&2; exit 2; }
verb=${1:-} owner=${2:-} want=${3:-}
case "$verb" in open | close) ;; *) usage ;; esac
case "$owner" in "" | *[!0-9]*) usage ;; esac
lock=$(aw_sim_lock)
ours() { [ "$(cat "$lock/pid" 2>/dev/null)" = "$owner" ]; }
let_go() {
  trap '' INT TERM HUP   # a second signal must not leave the simulator open
  aw_sim_close; release_lock "$lock"
}

if [ "$verb" = close ]; then
  if ours; then let_go; echo "The simulator lock is free."; else echo "This session does not have the simulator lock: nothing to close."; fi
  exit 0
fi

_lock_pid_alive "$owner" || usage   # the lock of a process that is gone holds nothing
pick=$(aw_sim_pick "$want")
if [ -z "$pick" ]; then echo "No simulator is named \"$want\". These are here:"; aw_sim_names | sed 's/^/  /'; exit 1; fi
udid=$(echo "$pick" | cut -f1); name=$(echo "$pick" | cut -f2)
if ! ours; then
  mkdir -p "$(dirname "$lock")"
  acquire_lock "$lock" "${SKILL_LOCK_TIMEOUT:-120}" || { echo "Another run still has the simulator (process $(cat "$lock/pid" 2>/dev/null), lock $lock). Try again later."; exit 75; }
fi
trap let_go EXIT; trap 'exit 130' INT; trap 'exit 143' TERM; trap 'exit 129' HUP
if [ "$(cat "$lock.booted" 2>/dev/null)" != "$udid" ] || ! aw_sims_open | cut -f1 | grep -qxF -- "$udid"; then
  aw_sim_boot "$udid" "$name" || exit $?
fi
echo "$owner" >"$lock/pid" || exit 1   # from here the session holds it, not this shell
trap - EXIT
printf '%s\t%s\n' "$udid" "$name"
