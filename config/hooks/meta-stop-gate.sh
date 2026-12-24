#!/usr/bin/env bash
# aw:meta-stop-gate — Stop hook (Claude Code only). Keeps the meta orchestrator from going idle while it owes
# something: an inbound peer message with no reply, a lane map or a "main moved" announcement not yet sent, an owner
# answer not relayed, a lapsed watch. `aw-meta stop-check` syncs the inbox from the transcript and decides; this
# script only maps its exit code. Any session that isn't the registered meta session passes straight through
# (aw-meta answers 0 at once). Exit 1 from aw-meta = obligations open → exit 2 with the list on stderr (fed back
# to the model). Everything else fails open.
set -uo pipefail
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen meta-stop-gate "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0

# The team: AW_META_TEAM when the lane launcher set it; else the tmux socket the session runs on (the launcher names it after the
# team), taken only when that team exists on disk (teams/<name>/team.json, or the legacy config's own team) and is not "default" (tmux's
# own socket). Anything else: no team selected. Mirrors scripts/meta-team-lib.sh.
if [ -z "${AW_META_TEAM:-}" ] && [ -n "${TMUX:-}" ]; then
  sock="${TMUX%%,*}"; sock="${sock##*/}"
  mroot="${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/meta"
  if [[ "$sock" =~ ^[a-z0-9][a-z0-9-]*$ ]] && [ "$sock" != default ] && { [ -f "$mroot/teams/$sock/team.json" ] || [ "$(jq -r 'if (.team | type) == "string" then .team else empty end' "$mroot/team.json" 2> /dev/null)" = "$sock" ]; }; then
    export AW_META_TEAM="$sock"
  fi
fi
META="${AW_META_BIN:-${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/bin/aw-meta}"
[ -x "$META" ] || exit 0   # not installed: nothing to gate

INPUT="$(cat 2>/dev/null || true)"
[ -n "$INPUT" ] || { failopen empty-input; exit 0; }
command -v jq > /dev/null 2>&1 || { failopen jq-missing; exit 0; }
SESSION="$(printf '%s' "$INPUT" | jq -r '.session_id // empty' 2>/dev/null)" || { failopen input-unparsable; exit 0; }
TRANSCRIPT="$(printf '%s' "$INPUT" | jq -r '.transcript_path // empty' 2>/dev/null)"
ACTIVE="$(printf '%s' "$INPUT" | jq -r '.stop_hook_active // false' 2>/dev/null)"
[ -n "$SESSION" ] && [ -n "$TRANSCRIPT" ] || { failopen field-missing; exit 0; }

# Retry guard (#4258): a session that has a retry-guard state file gets its problems turned into meta events. Only for a plain session id,
# and never blocks or fails the stop: its output is dropped and a failure only logs HOOK-FAILOPEN. stop-check below is unchanged.
# The ordinary session has no file and no marker, and costs two file tests. With a file: sync, and leave the marker <session>.synced
# beside it (emptied: no failed try counted yet). With the file gone (the guard removed it, or turn-origin's 24 h sweep did) and the
# marker there: sync once more with --json, so aw-meta resolves what it remembered. The marker goes only after a sync that RAN and
# passed: exit 0 and a JSON object on stdout (first byte `{`) (the team gate lets the hook through with exit 0 and no output, issue 4664). A try that
# fails, hangs or does not run keeps the marker and adds 1 to the count inside it. After PROBLEM_SYNC_MAX_TRIES tries the hook stops
# trying for that session (one fail-open line, `problem-sync-gave-up-*`); the 7 day sweep removes the marker. If the count can't be
# written (read-only folder) every Stop still tries once and logs one line, so it is never silent. Every sync is bounded by
# AW_META_PROBLEM_SYNC_BUDGET_MS (default 10000; 0 or no number = the default): `timeout` when there is one, else a watchdog that kills the tree (lib/kill-tree.sh).
PROBLEM_SYNC_MAX_TRIES=5
RG_DIR="${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/retry-guard"
FEED_DIR="${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/problem-feed"
# bounded_sync <outfile> <aw-meta args...>: runs aw-meta under the budget with stdout in <outfile>; returns its exit code (124 timeout, 137 killed).
bounded_sync() {
  local out="$1" ms="${AW_META_PROBLEM_SYNC_BUDGET_MS:-10000}" secs child wd rc=0 f d fired=""
  shift
  case "$ms" in '' | *[!0-9]*) ms=10000 ;; esac
  ms=$((10#$ms))   # 08 and 0800 are decimal, not a bad octal number
  [ "$ms" -gt 0 ] || ms=10000   # 0 is no limit for `timeout` and an instant kill for the watchdog: use the default for both
  secs="$((ms / 1000)).$(printf '%03d' "$((ms % 1000))")"
  if command -v timeout > /dev/null 2>&1; then
    AW_LOG_LEVEL=none timeout "$secs" "$META" "$@" > "$out" 2> /dev/null < /dev/null
    return $?
  fi
  d="$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)"
  for f in "$d/lib/kill-tree.sh" "$d/../lib/kill-tree.sh"; do
    if [ -f "$f" ]; then . "$f" 2> /dev/null && break; fi
  done
  type _aw_kill_tree > /dev/null 2>&1 || _aw_kill_tree() { local _c _k; kill -STOP "$1" 2> /dev/null; _k="$(pgrep -P "$1" 2> /dev/null)"; kill -9 "$1" 2> /dev/null; for _c in $_k; do _aw_kill_tree "$_c"; done; return 0; }
  AW_LOG_LEVEL=none "$META" "$@" > "$out" 2> /dev/null < /dev/null &
  child=$!
  # The watchdog leaves <outfile>.fired before it kills: aw-meta dies before its children, so the hook must not end it in between.
  [ "$out" = /dev/null ] || fired="$out.fired"
  # From there it ignores TERM: the host's TERM goes to the whole group, and a watchdog that dies between its STOP and its KILL
  # leaves aw-meta stopped for good (#5432). Not before the sleep, which would then ignore TERM too.
  ( sleep "$secs" 2> /dev/null && { trap '' TERM; [ -z "$fired" ] || : > "$fired"; _aw_kill_tree "$child"; } ) > /dev/null 2>&1 < /dev/null &
  wd=$!
  { wait "$child"; } 2> /dev/null || rc=$?
  # Reaped here with stderr closed: the hook goes on after this, and bash 3.2 (macOS) prints the ended job's notice
  # ("Terminated: 15 ( sleep ... )") on the hook's stderr wherever it reaps it later (#5193). The kill is a KILL, for the subshell
  # and its sleep: when the host starts the hook with TERM ignored, both ignore TERM too, and `wait` would last the whole budget.
  # A watchdog that fired is waited for instead: it ends once the tree under aw-meta is killed (#5356). With no output file there is
  # no mark: an aw-meta that died of a KILL (137) then counts as killed by the watchdog (#5432).
  if { [ -n "$fired" ] && [ -e "$fired" ]; } || { [ -z "$fired" ] && [ "$rc" -eq 137 ]; }; then { wait "$wd"; } 2> /dev/null; [ -z "$fired" ] || rm -f "$fired" 2> /dev/null
  else { _aw_kill_tree "$wd"; wait "$wd"; } 2> /dev/null; fi
  return "$rc"
}
# Issue 4664: a session that has a problem feed file (problem-feed/<producer>/<session>.json) counts as one that has a guard file.
# The glob is a bash builtin, no subprocess; a session id that is not a plain id never reaches it.
has_state_file() {
  local f
  [ -f "$RG_DIR/$SESSION.json" ] && return 0
  for f in "$FEED_DIR"/*/"$SESSION.json"; do [ -f "$f" ] && return 0; done
  return 1
}
if [[ "$SESSION" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$ ]]; then
  if has_state_file; then
    [ -d "$RG_DIR" ] || mkdir -p "$RG_DIR" 2> /dev/null   # a feed-only session may have no retry-guard folder; the marker lives there
    : 2> /dev/null > "$RG_DIR/$SESSION.synced" || true
    sync_out="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2> /dev/null)" || sync_out=/dev/null
    bounded_sync "$sync_out" problem-sync --session "$SESSION" || failopen "problem-sync-exit-$?"
    [ "$sync_out" = /dev/null ] || rm -f "$sync_out" 2> /dev/null
  elif [ -f "$RG_DIR/$SESSION.synced" ]; then
    tries=0
    read -r tries < "$RG_DIR/$SESSION.synced" 2> /dev/null || true
    [[ "$tries" =~ ^[0-9]{1,6}$ ]] || tries=0
    if [ "$tries" -lt "$PROBLEM_SYNC_MAX_TRIES" ]; then
      sync_out="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2> /dev/null)" || sync_out=/dev/null
      sync_rc=0
      bounded_sync "$sync_out" problem-sync --session "$SESSION" --json || sync_rc=$?
      sync_ran=0
      [ "$sync_rc" -eq 0 ] && [ -s "$sync_out" ] && [ "$(head -c1 "$sync_out" 2> /dev/null)" = "{" ] && sync_ran=1
      [ "$sync_out" = /dev/null ] || rm -f "$sync_out" 2> /dev/null
      if [ "$sync_ran" -eq 1 ]; then
        rm -f "$RG_DIR/$SESSION.synced" 2> /dev/null || failopen problem-sync-marker-stuck
      else
        tries=$((tries + 1))
        if [ "$sync_rc" -eq 0 ]; then why=not-run; else why="exit-$sync_rc"; fi
        # The count goes in by a new file and a rename: a folder that can't be written keeps the old marker as it is.
        { printf '%s\n' "$tries" > "$RG_DIR/$SESSION.synced.$$" && mv -f "$RG_DIR/$SESSION.synced.$$" "$RG_DIR/$SESSION.synced"; } 2> /dev/null || rm -f "$RG_DIR/$SESSION.synced.$$" 2> /dev/null
        if [ "$tries" -ge "$PROBLEM_SYNC_MAX_TRIES" ]; then failopen "problem-sync-gave-up-$why"; else failopen "problem-sync-$why"; fi
      fi
    fi
  fi
fi

args=(stop-check --session "$SESSION" --transcript "$TRANSCRIPT")
[ "$ACTIVE" = "true" ] && args+=(--hook-active)
OUT="$(AW_LOG_LEVEL=none "$META" "${args[@]}" 2>&1)"
rc=$?
case "$rc" in
  0) # the loop guard's "stop allowed …" warning: shown to the user, since exit 0 output otherwise goes nowhere
     [ -z "$OUT" ] || jq -nc --rawfile m <(printf '%s' "$OUT") '{systemMessage: $m}' 2> /dev/null
     exit 0 ;;
  1) printf '%s\n' "$OUT" >&2; exit 2 ;;
  *) failopen "meta-exit-$rc"; exit 0 ;;
esac
