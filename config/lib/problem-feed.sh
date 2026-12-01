#!/usr/bin/env bash
# config/lib/problem-feed.sh — the one writer of the problem feed files (issue 4664; contract docs/hooks/problem-feed.md).
# A producer hook keeps $AW_STATE_DIR/problem-feed/<producer>/<session>.json in the retry guard's file shape (version 1,
# policy "<producer>/1", problems{}), and aw-meta's problem-sync reads every such file of a session beside the retry
# guard's own. Sourced, never executed; defines pf_update only. bash 3.2 compatible.
# The lock and the rename are lifted from config/lib/retry-guard.sh (rg_lock, rg_update), which keeps its own copy: the
# retry guard's files and tests stay as they are. A hook sources this file only when it has a problem to write, so a hook's
# ordinary call never pays for it.

PF_LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PF_LOCK=""

# _pf_lock <file>: the mkdir lock <file>.lock holding this pid (locks.sh's lock). Retries every 50 ms for 2 s; a dead
# holder's lock is reclaimed with locks.sh's _lock_reclaim_dead when locks.sh sits beside this file.
_pf_lock() {
  local lk="$1.lock" i=0
  if [ -f "$PF_LIB_DIR/locks.sh" ]; then . "$PF_LIB_DIR/locks.sh" 2> /dev/null; fi
  while ! mkdir "$lk" 2> /dev/null; do
    if command -v _lock_reclaim_dead > /dev/null 2>&1 && _lock_reclaim_dead "$lk" 2> /dev/null; then continue; fi
    i=$((i + 1)); [ "$i" -ge 40 ] && return 1
    sleep 0.05
  done
  printf '%s\n' "$$" > "$lk/pid" 2> /dev/null || true
  PF_LOCK="$lk"
}
_pf_unlock() {
  [ -n "$PF_LOCK" ] || return 0
  rm -f "$PF_LOCK/pid" 2> /dev/null
  rmdir "$PF_LOCK" 2> /dev/null
  PF_LOCK=""
}

_pf_update() {
  local producer="$1" sid="$2" prog="$3" dir f tmp cur policy
  shift 3
  [[ "$producer" =~ ^[a-z][a-z0-9-]{0,63}$ ]] || return 1
  [[ "$sid" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$ ]] || return 1
  policy="$producer/1"
  dir="${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/problem-feed/$producer"
  f="$dir/$sid.json"
  [ -d "$dir" ] || { mkdir -p "$dir" 2> /dev/null && chmod 700 "$dir" 2> /dev/null; } || return 1
  _pf_lock "$f" || return 1
  cur='null'
  if [ -f "$f" ]; then
    cur="$(jq -c --arg p "$policy" 'if type == "object" and .version == 1 and .policy == $p then . else null end' "$f" 2> /dev/null)" || cur='null'
    [ -n "$cur" ] || cur='null'
  fi
  tmp="$f.tmp.$$"
  if printf '%s' "$cur" | jq -c --arg p "$policy" --arg sid "$sid" --arg provider "${AW_PROVIDER:-claude}" "$@" '
      (now | floor | todate) as $iso
      | (. // {version: 1, policy: $p, session: $sid, provider: $provider, problems: {}})
      | .updatedAt = $iso
      | '"$prog" > "$tmp" 2> /dev/null && [ -s "$tmp" ] && mv -f "$tmp" "$f"; then
    _pf_unlock; return 0
  fi
  rm -f "$tmp"; _pf_unlock; return 1
}

# pf_update <producer> <session> <jq program> [jq args...]: under the lock, read the producer's file for the session (a
# missing, unreadable, other-version or other-policy file is a fresh one), run the program on it ($sid, $p, $provider and
# any args are bound; `.problems` is the map to change), set .updatedAt, write the whole result to <file>.tmp.<pid> and
# rename it over <file>. Files are 0600 in a 0700 folder. Returns 1 when the producer or session id is not a plain name,
# or the folder, the lock or the write failed (the caller fails open).
pf_update() { ( umask 077; _pf_update "$@" ); }
