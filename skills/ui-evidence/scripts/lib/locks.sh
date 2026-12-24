#!/usr/bin/env bash
# skills/ui-evidence/scripts/lib/locks.sh — sources the repo's canonical
# mkdir-based mutex primitives (config/lib/locks.sh, owned by this plan) and
# adds only the ui-evidence-specific composite: the box-wide stack lock (one
# slot) and a slot of the box-wide heavy-job lock (AW_HEAVY_SLOTS, default 2:
# at most two heavy jobs at a time), taken together and released even on
# failure (Global Constraints — a real Playwright run is a heavy job, and
# :3000/:5002/Postgres/Redis are shared by every session on the box).
# Self-directory that works sourced from bash (BASH_SOURCE) and zsh (empty BASH_SOURCE; $0 is the sourced file at top level).
_aw_ev_self="${BASH_SOURCE[0]:-$0}"
_aw_ev_dir="$(cd "$(dirname "$_aw_ev_self")" 2>/dev/null && pwd)"
_aw_ev_canon="$_aw_ev_dir/../../../../config/lib/locks.sh"
[ -f "$_aw_ev_canon" ] || _aw_ev_canon="${AW_TOOLKIT:-${HOME:-/nonexistent}/.agentic-workflow/toolkit}/config/lib/locks.sh"
source "$_aw_ev_canon"
unset _aw_ev_self _aw_ev_dir _aw_ev_canon

with_stack_lock_and_heavy_job_lock() {
  local timeout_s="$1"; shift
  local stack_lock="${AW_QA_STACK_LOCK:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/locks/qa-stack.lock}"
  local heavy_lock="${AW_HEAVY_JOB_LOCK:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/locks/heavy-job.lock}"
  mkdir -p "$(dirname "$stack_lock")" "$(dirname "$heavy_lock")"

  # Wider lock first (box-wide stack lock), then the session-scoped one, to
  # avoid a box-wide/session-wide deadlock ordering inversion.
  acquire_lock "$stack_lock" "$timeout_s" || { echo "could not acquire qa-stack.lock within ${timeout_s}s" >&2; return 1; }
  local heavy_slot
  if ! heavy_slot="$(acquire_any_lock "$heavy_lock" "${AW_HEAVY_SLOTS:-2}" "$timeout_s")"; then
    release_lock "$stack_lock"
    echo "could not acquire a heavy-job.lock slot within ${timeout_s}s" >&2
    return 1
  fi

  # Both locks are freed no matter how the command exits (crash, timeout, or
  # normal failure) — Global Constraints requires this. Released explicitly
  # after the command: zsh has no RETURN trap, and the command always returns here.
  local rc=0
  "$@" || rc=$?
  release_lock "$heavy_slot"
  release_lock "$stack_lock"
  return $rc
}
