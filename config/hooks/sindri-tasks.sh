#!/usr/bin/env bash
# aw:sindri-tasks — UserPromptSubmit hook. Tells a session once that a Sindri fix task is waiting on the
# branch it works on (spec 2026-11-04-sindri-pr-review-page-design.md §8.2). Sindri keeps one file per head:
# $AW_SINDRI_HOME/fix-tasks/<sha256 of "<head-owner>/<head-repo>:<branch>">.json, {"tasks":[{"item","pr"}]}.
# Prints one line per task not yet shown to this session (ids and numbers only, never finding text) and
# records it in fix-tasks/seen/<session id>. Seen files older than 7 days are pruned on the way.
# Starts no .NET process. Silent in child sessions (AW_JUDGE_CHILD, AW_SINDRI_CHILD), without a git origin
# on GitHub, with nothing new, or on any error. Exits 0 always; bounded at 1500 ms of wall-clock time overall (AW_SINDRI_TASKS_BUDGET_MS), whole script included.
# HOOK-FAILOPEN: only the budget timeout is logged (config/lib/failopen.sh, installed at <hooks>/lib/failopen.sh).
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen sindri-tasks "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
[ -n "${AW_JUDGE_CHILD:-}${AW_SINDRI_CHILD:-}" ] && exit 0
# HOOK-WATCHDOG (#3778): the host timeout is a backstop; the hook ends itself first. The whole script runs in a child bash
# that a watchdog kills after a WALL-CLOCK budget (AW_SINDRI_TASKS_BUDGET_MS, default 1500 ms), counted from the hook's start and covering every
# command, not a count of sleep passes. On a spent budget it writes one failopen `timeout` row and the hook prints nothing.
# The output is printed only at the very end, so a kill never leaves a half answer. A normal run ends the watchdog.
if [ -z "${AW_HOOK_WD_INNER:-}" ] && [ -z "${AW_SINDRI_CHILD:-}" ]; then
  _aw_ms="${AW_SINDRI_TASKS_BUDGET_MS:-1500}"; case "$_aw_ms" in '' | *[!0-9]*) _aw_ms=1500 ;; esac
  # Kill a process and everything under it, by pid only: _aw_kill_tree from config/lib/kill-tree.sh, installed beside
  # failopen.sh. Without the lib (an older install) the fallback below is the lib's line word for word
  # (config/lib/tests/kill-tree.test.sh), so a timed-out script still leaves no judge running.
  for _aw_f in "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/lib/kill-tree.sh" "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/../lib/kill-tree.sh"; do
    if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
  done
  type _aw_kill_tree > /dev/null 2>&1 || _aw_kill_tree() { local _c _k; kill -STOP "$1" 2> /dev/null; _k="$(pgrep -P "$1" 2> /dev/null)"; kill -9 "$1" 2> /dev/null; for _c in $_k; do _aw_kill_tree "$_c"; done; return 0; }
  # The trap is set before anything it cleans up exists: a TERM right after the script starts must find it (#5391).
  _aw_tmp=""; _aw_child=""; _aw_wd=""; _aw_fired=""
  # End everything this wrapper started, then the wrapper. bash sets $! at the fork, one command before _aw_child or _aw_wd has it,
  # so a signal between the two takes the pid from $! (set +u: bash 3.2 stops on an unset $!). Before the second fork $! is still the
  # script, not the watchdog. stderr is closed for good: bash prints a "Killed" notice for a job that ends in here.
  _aw_end() {
    exec 2> /dev/null; set +u
    [ -n "$_aw_child" ] || _aw_child="$!"
    [ -n "$_aw_wd" ] || [ "$!" = "$_aw_child" ] || _aw_wd="$!"
    # A watchdog that fired may be inside its kill pass: it has sent STOP to a process and not yet its KILL. Ended there, it leaves
    # that process stopped for good (#5432). So it is left to finish, as the normal end below leaves it. STOP first: .wd-fired is
    # written before the pass starts, so a watchdog that stopped without it has not sent a STOP yet and is ended right here, before
    # the pass over the script's tree: a wrapper that dies in that pass must not leave it stopped. With no temp dir there is no
    # .wd-fired to read, so the watchdog is left too: one that has not fired finds the script gone at its budget and ends.
    if [ -z "$_aw_fired" ] && [ -n "$_aw_wd" ]; then
      kill -STOP "$_aw_wd"
      if [ -z "$_aw_tmp" ] || [ -e "$_aw_tmp/.wd-fired" ]; then _aw_fired=1; kill -CONT "$_aw_wd"; else _aw_kill_tree "$_aw_wd"; fi
    fi
    [ -z "$_aw_child" ] || _aw_kill_tree "$_aw_child"
    [ -z "$_aw_tmp" ] || rm -rf "$_aw_tmp"
    exit 0
  }
  trap '_aw_end' TERM INT
  # No command substitution from here to the wrapper's end: bash 5.2 runs a trap inside its parser when the signal lands as it reads
  # one to expand it, the trap dies on "unexpected EOF" and the signal is lost (#5391).
  # The script's temp files go in a dir this bash owns and removes on every path: a killed script runs no EXIT trap.
  # The braces hold bash's own "Terminated" notice too, when the host's group TERM ends the mkdir.
  _aw_tmp="${TMPDIR:-/tmp}/aw-hook.$$.$RANDOM$RANDOM"; { mkdir -m 700 "$_aw_tmp"; } 2> /dev/null || _aw_tmp=""
  AW_HOOK_WD_INNER=1 AW_HOOK_WD_TMP="$_aw_tmp" "$BASH" "${BASH_SOURCE[0]}" "$@" 0<&0 &
  _aw_child=$!
  # The watchdog ignores TERM and says so with .wd-up. One group TERM can be lost twice: in the script, which has the wrapper's handler
  # for a moment after the fork, and here, when bash 3.2 blocks in wait with its trap pending. The watchdog then still ends the script.
  (
    trap '' TERM; set +eu
    [ -z "$_aw_tmp" ] || : > "$_aw_tmp/.wd-up"
    printf -v _aw_s '%d.%03d' "$((_aw_ms / 1000))" "$((_aw_ms % 1000))"; sleep "$_aw_s" || exit 0
    kill -0 "$_aw_child" 2> /dev/null || exit 0   # the script is gone: a wrapper with no temp dir left this watchdog (#5432)
    [ -z "$_aw_tmp" ] || : > "$_aw_tmp/.wd-fired"
    failopen timeout
    _aw_kill_tree "$_aw_child"
  ) > /dev/null 2>&1 < /dev/null &
  _aw_wd=$!
  # Don't wait before the watchdog is up: until then a TERM ends it. Builtins only, under 1 ms on an idle box, and with a limit.
  _aw_n=0
  while [ -n "$_aw_tmp" ] && [ ! -e "$_aw_tmp/.wd-up" ] && [ "$_aw_n" -lt 20000 ] && kill -0 "$_aw_wd" 2> /dev/null; do _aw_n=$((_aw_n + 1)); done
  _aw_rc=0
  { wait "$_aw_child"; } 2> /dev/null || _aw_rc=$?
  # A watchdog that fired is left to finish killing the tree under the script; any other is ended here. With no temp dir there is
  # no .wd-fired: a script that died of a KILL (137) then counts as killed by the watchdog.
  if { [ -n "$_aw_tmp" ] && [ ! -e "$_aw_tmp/.wd-fired" ]; } || { [ -z "$_aw_tmp" ] && [ "$_aw_rc" -ne 137 ]; }; then
    # KILL, not TERM: when the host starts the hook with TERM ignored, the watchdog and its sleep ignore it too (#5356). STOP first, so
    # it can't start its sleep in between. Reaped here with stderr closed, or bash prints the "Killed" notice.
    { kill -STOP "$_aw_wd"; pkill -9 -P "$_aw_wd"; kill -9 "$_aw_wd"; wait "$_aw_wd"; } 2> /dev/null
  else
    _aw_fired=1   # kept in a variable: the rm below removes .wd-fired, and a TERM after it must still leave the watchdog (#5432)
  fi
  [ -z "$_aw_tmp" ] || rm -rf "$_aw_tmp"
  if [ "$_aw_rc" -eq 137 ]; then _aw_rc=0; fi
  exit "$_aw_rc"
fi
command -v jq > /dev/null 2>&1 || exit 0
INPUT="$(cat 2> /dev/null || true)"
[ -n "$INPUT" ] || exit 0
SID="$(printf '%s' "$INPUT" | jq -r '.session_id // empty' 2> /dev/null)" || exit 0
case "$SID" in '' | *[!A-Za-z0-9-]*) exit 0 ;; esac

OUT_FILE="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2> /dev/null)" || exit 0
IDS_FILE="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2> /dev/null)" || { rm -f "$OUT_FILE"; exit 0; }
trap 'rm -f "$OUT_FILE" "$IDS_FILE"' EXIT

work() {
  local home ft url path head hash line item pr
  home="${AW_SINDRI_HOME:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/sindri-app}"
  ft="$home/fix-tasks"
  [ -d "$ft/seen" ] && find "$ft/seen" -type f -mtime +7 -delete 2> /dev/null
  url="$(git remote get-url origin 2> /dev/null)" || return 0
  # https://github.com/o/r(.git), git@github.com:o/r(.git), ssh://git@github.com/o/r(.git)
  path="$(printf '%s' "$url" | sed -nE 's#^(https?://([^@/]+@)?|ssh://([^@/]+@)?|git@)github\.com[:/]+([^/]+/[^/]+)$#\4#p')"
  path="${path%.git}"
  path="${path%/}"
  case "$path" in */*/* | '' | */) return 0 ;; esac
  head="$(git symbolic-ref --short -q HEAD 2> /dev/null)" || return 0
  [ -n "$head" ] || return 0
  head="$(printf '%s' "$path" | tr '[:upper:]' '[:lower:]'):$head"
  if command -v sha256sum > /dev/null 2>&1; then
    hash="$(printf '%s' "$head" | sha256sum | cut -d' ' -f1)"
  else
    hash="$(printf '%s' "$head" | shasum -a 256 | cut -d' ' -f1)"
  fi
  [ -f "$ft/$hash.json" ] || return 0
  while IFS=$'\t' read -r item pr; do
    [[ "$item" =~ ^ITM-[0-9a-f]{32}$ ]] || continue
    [[ "$pr" =~ ^[0-9]+$ ]] || continue
    [ -f "$ft/seen/$SID" ] && grep -qxF "$item" "$ft/seen/$SID" 2> /dev/null && continue
    printf 'Fix task %s on #%s is waiting. `sindri review tasks` shows it.\n' "$item" "$pr" >> "$OUT_FILE"
    printf '%s\n' "$item" >> "$IDS_FILE"
  done < <(jq -r '(.tasks // []) | if type == "array" then .[] else empty end | select(type == "object") | [.item, .pr] | @tsv' "$ft/$hash.json" 2> /dev/null)
  return 0
}

# work runs in this bash: the watchdog bounds it now, and on a spent budget it kills the whole tree, git included (#3778).
work > /dev/null 2>&1
[ -s "$OUT_FILE" ] || exit 0
HOME_DIR="${AW_SINDRI_HOME:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/sindri-app}"
mkdir -p "$HOME_DIR/fix-tasks/seen" 2> /dev/null && chmod 700 "$HOME_DIR/fix-tasks" "$HOME_DIR/fix-tasks/seen" 2> /dev/null
cat "$IDS_FILE" >> "$HOME_DIR/fix-tasks/seen/$SID" 2> /dev/null
cat "$OUT_FILE"
exit 0
