#!/usr/bin/env bash
# config/lib/locks.sh — canonical mkdir-based mutexes for this repo. Owned by
# Plan 6 (UI evidence); Plan 4 sources this same file rather than defining its
# own lock primitives. Two callers care about this: a box-wide lock (a shared
# resource like the local web-app stack, used by many sessions on one box) and
# a per-session heavy-job lock (a real Playwright/build/test run).
#
# acquire_lock <dir> <timeout_s> / release_lock <dir>: one mutex (mkdir to take,
# rmdir to release, after removing its pid file). The QA-stack lock is one of these.
#
# acquire_any_lock <base_dir> <slots> <timeout_s>: a lock with <slots> slots.
# Slot 1 is <base_dir> itself, slot k is <base_dir>.k (k = 2..slots), each its own
# mkdir mutex. It takes the first free slot and prints that slot's dir on stdout:
#   slot="$(acquire_any_lock "$lock" "${AW_HEAVY_SLOTS:-2}" 600)" || exit 75
#   ...; release_lock "$slot"
# A holder that knows only <base_dir> (acquire_lock, sindri's TS lock on an older
# build) holds slot 1, so the holders never outnumber the slots. The box-wide
# heavy-job lock (AW_HEAVY_JOB_LOCK, AW_HEAVY_SLOTS, default 2) is one of these.
#
# A holder records its pid in <dir>/pid: $$, the shell that called acquire, which is
# the one that releases (BASHPID would be the short-lived subshell of
# slot="$(acquire_any_lock ...)"). A waiter that finds a pid file naming a dead process
# (SIGKILL, a cleared session) reclaims the lock. The C# ui-evidence holder writes the same
# <dir>/pid, and an older one only <dir>/owner, whose first word is its pid; both are read.
# A dir with neither file and no entries at all (a holder killed between its mkdir and its pid
# write) is freed once over two minutes old (GNU find -mmin +1 truncates; Sindri waits one); younger is a holder mid-write, and rmdir fails if it
# writes meanwhile. A dir holding other files (sindri's TS lock) is never reclaimed.

# Self-directory that works sourced from bash (BASH_SOURCE) and zsh (empty BASH_SOURCE; $0 is the sourced file at top level).
_aw_locks_self="${BASH_SOURCE[0]:-$0}"
_aw_locks_dir="$(cd "$(dirname "$_aw_locks_self")" 2>/dev/null && pwd)"
[ -f "$_aw_locks_dir/heavy-config.sh" ] || _aw_locks_dir="${AW_TOOLKIT:-${HOME:-/nonexistent}/.agentic-workflow/toolkit}/config/lib"
. "$_aw_locks_dir/heavy-config.sh"
unset _aw_locks_self _aw_locks_dir

# _lock_pid_alive <pid>: 0 (alive) unless the pid is a number whose process is gone.
_lock_pid_alive() {
  case "$1" in ''|*[!0-9]*) return 0 ;; esac
  kill -0 "$1" 2>/dev/null && return 0
  [ -d "/proc/$1" ] && return 0
  # No /proc (macOS): kill -0 also fails for another user's live process.
  if [ ! -d /proc/self ] && ps -p "$1" >/dev/null 2>&1; then return 0; fi
  return 1
}

# _lock_take <dir>: mkdir the mutex and record this shell's pid in it.
_lock_take() {
  mkdir "$1" 2>/dev/null || return 1
  # An outbox writer can pause after mkdir. A waiter may have removed the
  # empty directory or replaced it with a new lease before we resume.
  case "$1" in
    *.jsonl.lock)
      (
        # Keep the directory fixed through publication, even if its name is reused.
        [ ! -L "$1" ] && CDPATH= cd -P -- "$1" || exit 1
        [ ! -e pid ] && [ ! -L pid ] || exit 1
        set -C
        printf '%s\n' "$$" > pid || exit 1
        for marker in pid.reclaim.* owner.reclaim.*; do
          if [ -e "$marker" ]; then
            rm -f pid
            exit 1
          fi
        done
      ) 2>/dev/null
      return $?
      ;;
  esac
  printf '%s\n' "$$" > "$1/pid" 2>/dev/null || true
  return 0
}

# _lock_reclaim_orphan <dir>: <dir> has no holder file, only <pid|owner>.reclaim.<N>* leftovers of a reclaimer killed
# between its mv and its rm. Free it when every such N is dead; a live N is mid-step, so the dir is left alone, until
# the dir is over 6 h old (a reused pid, or a reclaimer that failed without dying): then it is freed whoever N is.
_lock_reclaim_orphan() {
  local dir="$1" f n m left=() aged=""
  if [ -z "$(ls -A "$dir" 2>/dev/null)" ]; then
    [ -n "$(find "$dir" -maxdepth 0 -mmin +1 2>/dev/null)" ] && rmdir "$dir" 2>/dev/null
    return
  fi
  [ -n "$(find "$dir" -maxdepth 0 -mmin +360 2>/dev/null)" ] && aged=1
  for f in "$dir"/pid.reclaim.* "$dir"/owner.reclaim.*; do
    [ -e "$f" ] || continue
    n="${f##*.reclaim.}"; n="${n%%[!0-9]*}"
    [ -n "$aged" ] || { [ -n "$n" ] && ! _lock_pid_alive "$n"; } || return 1
    # A dead reclaimer may have moved a newer writer's pid before it died.
    case "$dir" in
      *.jsonl.lock)
        local recorded
        [ -f "$f" ] && [ ! -L "$f" ] || return 1
        recorded="$(cat "$f" 2>/dev/null)" || return 1
        _lock_pid_alive "${recorded%% *}" && return 1
        ;;
    esac
    left+=("$f")
  done
  [ "${#left[@]}" -gt 0 ] || return 1
  for f in "${left[@]}"; do
    m="${f%.reclaim.*}.reclaim.$$"
    mv "$f" "$m" 2>/dev/null || return 1
    rm -f "$m"
  done
  rmdir "$dir" 2>/dev/null
}

# _lock_reclaim_dead <dir>: free <dir> when its holder file names a dead process. The holder
# file is <dir>/pid, else the C# ui-evidence holder's <dir>/owner ('<pid> <utc> ui-evidence'; its
# first word is the pid). The file is moved aside first (only one waiter's mv wins); if what was
# moved is not the dead line read, the dir changed hands in between and the file goes back.
_lock_reclaim_dead() {
  local dir="$1" file="$1/pid" line pid moved
  [ -f "$file" ] || file="$dir/owner"
  [ -f "$file" ] || { _lock_reclaim_orphan "$dir"; return; }
  line="$(cat "$file" 2>/dev/null)" || return 1
  pid="${line%% *}"
  _lock_pid_alive "$pid" && return 1
  moved="$file.reclaim.$$"
  mv "$file" "$moved" 2>/dev/null || return 1
  if [ "$(cat "$moved" 2>/dev/null)" != "$line" ]; then
    mv "$moved" "$file" 2>/dev/null || true
    return 1
  fi
  rm -f "$moved" "$dir/pid" "$dir/owner"
  rmdir "$dir" 2>/dev/null
}

acquire_lock() {
  local lock_dir="$1" timeout_s="$2" waited=0 printed=0
  while ! _lock_take "$lock_dir"; do
    _lock_reclaim_dead "$lock_dir" && continue
    if [ "$printed" -eq 0 ]; then
      echo "waiting on lock: $lock_dir" >&2
      printed=1
    fi
    [ "$waited" -ge "$timeout_s" ] && return 1
    sleep 1
    waited=$((waited + 1))
  done
  return 0
}

release_lock() {
  local lock_dir="$1"
  rm -f "$lock_dir/pid" 2>/dev/null
  rmdir "$lock_dir" 2>/dev/null || true
}

acquire_any_lock() {
  local base="$1" slots="$2" timeout_s="$3" waited=0 printed=0 k dir heavy="" reserve=0 given reserve_blocked cap_now reserve_now
  case "$slots" in ''|*[!0-9]*) slots=1 ;; esac
  [ "$slots" -ge 1 ] || slots=1
  given="$slots"
  # The box-wide heavy-job lock only (#2061): the cap file wins over <slots> and a non-meta taker stays off the meta
  # reserve, both read again on every pass like the heavy wrapper does. Every other lock counts the slots it was given.
  [ "$base" = "${AW_HEAVY_JOB_LOCK:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/locks/heavy-job.lock}" ] && heavy=1
  while :; do
    reserve_blocked=0
    # The cap falls back to the given count each pass, so taking the cap file away restores it.
    if [ -n "$heavy" ]; then slots="$(heavy_cap "$given")"; reserve="$(heavy_reserve "$slots")"; fi
    k=1
    while [ "$k" -le "$slots" ]; do
      if [ -n "$heavy" ] && [ "${AW_HEAVY_PRIORITY:-}" != meta ] && [ "$k" -le "$reserve" ]; then
        # A free slot skipped for the reserve means only the reserve kept this pass from a slot.
        if [ "$k" -eq 1 ]; then dir="$base"; else dir="$base.$k"; fi
        [ -d "$dir" ] || reserve_blocked=1
        k=$((k + 1)); continue
      fi
      if [ "$k" -eq 1 ]; then dir="$base"; else dir="$base.$k"; fi
      if _lock_take "$dir" || { _lock_reclaim_dead "$dir" && _lock_take "$dir"; }; then
        # Take-then-check (#2718): the cap and reserve were read before the take, so read them again now the slot is ours.
        # Over the cap, or inside the reserve for a non-meta taker: give the slot back and go on.
        if [ -n "$heavy" ]; then
          cap_now="$(heavy_cap "$given")"; reserve_now="$(heavy_reserve "$cap_now")"
          if [ "$k" -gt "$cap_now" ] || { [ "${AW_HEAVY_PRIORITY:-}" != meta ] && [ "$k" -le "$reserve_now" ]; }; then
            release_lock "$dir"; k=$((k + 1)); continue
          fi
        fi
        printf '%s\n' "$dir"
        return 0
      fi
      k=$((k + 1))
    done
    if [ "$printed" -eq 0 ]; then
      echo "waiting on lock: $base (all $slots slots busy)" >&2
      printed=1
    fi
    [ "$waited" -ge "$timeout_s" ] && return 1
    sleep 1
    # A pass blocked only by the reserve (it skipped a free reserved slot) doesn't count toward the timeout, as in the heavy
    # wrapper (owner 2026-10-17). Any other pass counts, so a taker never waits forever behind ordinary busy slots.
    [ "$reserve_blocked" = 1 ] || waited=$((waited + 1))
  done
}
