#!/usr/bin/env bash
# aw:prompt-sort — UserPromptSubmit hook (prompt sorter, Plan C). Sorts the real
# user prompt with `judge prompt-sort` (ONE batched Jev call) and prints a short
# scaffold note ONLY when a scaffold fires (all scaffold switches ship off, so
# by default this records a decision and prints nothing).
#
# Fails open: always exits 0; any failure, timeout (hard kill of the whole script
# after AW_PROMPT_SORT_BUDGET_MS of wall-clock time, default 4000) or bad judge output prints nothing.
# Machine text and slash commands never reach node (same prefixes as
# turn-origin.sh and judge/src/prompt-sort/tier1.ts). Never prints skill names:
# Skill selection stays with the host.
set -uo pipefail
# HOOK-FAILOPEN: record why this hook printed nothing (config/lib/failopen.sh, installed at <hooks>/lib/failopen.sh).
# Logging only, in a subshell with its output discarded: it never changes this hook's exit code or output.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen prompt-sort "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# HOOK-WATCHDOG (#3778): the host timeout is a backstop; the hook ends itself first. The whole script runs in a child bash
# that a watchdog kills after a WALL-CLOCK budget (AW_PROMPT_SORT_BUDGET_MS, default 4000 ms), counted from the hook's start and covering every
# command, not a count of sleep passes. On a spent budget it writes one failopen `timeout` row and the hook prints nothing.
# The output is printed only at the very end, so a kill never leaves a half answer. A normal run ends the watchdog.
if [ -z "${AW_HOOK_WD_INNER:-}" ] && [ -z "${AW_JUDGE_CHILD:-}" ]; then
  _aw_ms="${AW_PROMPT_SORT_BUDGET_MS:-4000}"; case "$_aw_ms" in '' | *[!0-9]*) _aw_ms=4000 ;; esac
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
# The images a hook sends the judge (config/lib/image-paths.sh, installed beside failopen.sh). Without it the hook sends none, as before.
for _aw_f in "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/lib/image-paths.sh" "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/../lib/image-paths.sh"; do
  if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
done
type aw_images_attach > /dev/null 2>&1 || { aw_images_attach() { printf '%s' "$1"; }; aw_image_paths() { :; }; aw_image_files() { cat > /dev/null; }; }
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0

INPUT="$(cat 2>/dev/null || true)"
[ -n "$INPUT" ] || exit 0
command -v jq >/dev/null 2>&1 || exit 0
PROMPT="$(printf '%s' "$INPUT" | jq -r '.prompt // empty' 2>/dev/null)" || exit 0
[ -n "$PROMPT" ] || exit 0
SESSION_ID="$(printf '%s' "$INPUT" | jq -r '.session_id // empty' 2>/dev/null)"

case "$PROMPT" in
  "<"*|"[Request interrupted"*|"Another Claude session sent a message"*|"Base directory for this skill"*|"Caveat:"*|"This session is being continued"*) exit 0 ;;
esac
# "/bugFixOrchestrator FRN-1", "/clear": slash word then space or end. A pasted
# absolute path ("/Users/joi/x") has "/" after the first segment and passes.
if grep -qE '^[[:space:]]*/[A-Za-z][A-Za-z0-9:_-]*([[:space:]]|$)' <<<"$PROMPT"; then exit 0; fi

command -v judge >/dev/null 2>&1 || exit 0
PAYLOAD="$(jq -nc --rawfile p <(printf '%s' "$PROMPT") --arg s "$SESSION_ID" '{prompt:$p, sessionId:$s}' 2>/dev/null)" || exit 0
# Use the same validated repo and toolkit catalogs as aw-commands show.
if [ "${AW_PROMPT_SORT_COMMANDS:-0}" = 1 ] && command -v aw-commands >/dev/null 2>&1; then
  matches="$(aw-commands search --json " ${PROMPT:0:4000}" 2>/dev/null)" || matches="[]"
  candidates="$(printf '%s' "$matches" |
    jq -c 'reduce .[] as $e ({}; .[$e.id] //= $e.purpose)' 2>/dev/null)" || candidates="{}"
  PAYLOAD="$(jq -c --argjson candidates "$candidates" '. + {commands:$candidates}' <<< "$PAYLOAD")" || exit 0
fi
OUT_FILE="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2>/dev/null)" || exit 0
IN_FILE="$(mktemp "${AW_HOOK_WD_TMP:-${TMPDIR:-/tmp}}/aw-hook.XXXXXX" 2>/dev/null)" || { rm -f "$OUT_FILE"; exit 0; }
trap 'rm -f "$OUT_FILE" "$IN_FILE"' EXIT

PAYLOAD="$(aw_images_attach "$PAYLOAD" "$(aw_image_paths "$PROMPT" prompt-sort)")"
printf '%s' "$PAYLOAD" > "$IN_FILE" 2>/dev/null || exit 0
# judge is a DIRECT child of this bash (stdin from a file, no subshell or pipe around it), so the watchdog's
# tree kill reaches it on a spent budget. Wrapped in ( … ) it was a grandchild and outlived the hook (#3778).
AW_SESSION_ID="$SESSION_ID" judge prompt-sort < "$IN_FILE" > "$OUT_FILE" 2>/dev/null &
PID=$!
# The wall-clock budget is the watchdog above: it kills judge, then this script, and logs `timeout`.
# A crashed or failed judge never contributes output; the prompt proceeds.
wait "$PID" 2>/dev/null || exit 0
CONTEXT="$(jq -r '.context // empty' "$OUT_FILE" 2>/dev/null)" || exit 0
if [ -n "${matches:-}" ]; then
  selected="${CONTEXT##*$'\n'}"
  case "$selected" in
    "Project helper: aw-commands show "*)
      id="${selected#Project helper: aw-commands show }"
      helper="$(jq -c --arg id "$id" 'first(.[] | select(.id == $id) | {id, run, effects}) | select((tojson | length) <= 1200)' <<< "$matches" 2>/dev/null)" || helper=""
      [ -z "$helper" ] || CONTEXT="$CONTEXT"$'\n'"Catalog entry: $helper"
      ;;
  esac
fi
[ -n "$CONTEXT" ] && printf '%s\n' "$CONTEXT"
exit 0
