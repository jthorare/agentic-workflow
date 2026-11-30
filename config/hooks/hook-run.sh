#!/usr/bin/env bash
# config/hooks/hook-run.sh <id> <script> [args...] — the Claude Code cost wrapper (issue 4256, docs/hooks/hook-costs.md).
#
# The installers put it in front of the wrapped Claude hooks only (aw_hook_cost_wrapped in
# config/hooks/adapters/install-lib.sh): `<hooks>/hook-run.sh aw:done-gate <hooks>/done-gate.sh # aw:done-gate`. The
# Bash safety group is never wrapped. It reads stdin once, runs <script> with that text on stdin, passes the script's
# stdout, stderr and exit code through unchanged, then appends one record through <hooks>/lib/hook-cost.sh: ids, counts
# and codes only. While records are on, the script sees AW_HOOK_CALL=<sid>:<pid>:<t0>, the same id the record's "call"
# holds. A missing script still exits 127. With the lib missing it only passes the call through. No set -e: nothing here
# may change the hook's result. Not a hook itself: it prints nothing of its own. bash 3.2 compatible.
#
# Pipes only, never a temp file (issue 4621): a full or unwritable TMPDIR can't empty the hook's output. The script
# runs inside one process substitution whose stdout is a small result pipe (fd 6 here, fd 5 inside):
#   stdin text -> script -> stdout -> a reader that prints it to the real stdout (fd 8) and reports `o <bytes>`
#                        -> stderr -> a reader that prints it to the real stderr (fd 9) and reports `e <bytes>`
# plus `p <pid>` (the script's pid) and `r <exit code>`. The wrapper returns when that pipe ends, so the readers have
# printed everything. Each reader holds its stream until the stream ends, then prints it once. A NUL byte in the
# payload or in the output is dropped (bash can't hold one); everything else passes byte for byte.

_t0="${EPOCHREALTIME:-}"
_id="${1:-}"
_script="${2:-}"
[ $# -ge 2 ] && shift 2 || shift $#
[ -n "$_id" ] || { _id="${_script##*/}"; _id="${_id%.sh}"; }
# _slurp <var>: all of stdin into <var>.
_slurp() { IFS= read -r -d '' "$1" || true; }
_in=""
_slurp _in

_re_ev='"hook_event_name"[[:space:]]*:[[:space:]]*"([^"]*)"'
_re_sid='"session_id"[[:space:]]*:[[:space:]]*"([^"]*)"'
_ev="" _sid=""
[[ $_in =~ $_re_ev ]] && _ev="${BASH_REMATCH[1]}"
[[ $_in =~ $_re_sid ]] && _sid="${BASH_REMATCH[1]}"
case "${BASH_SOURCE[0]}" in */*) _lib="${BASH_SOURCE[0]%/*}" ;; *) _lib=. ;; esac
_lib="$_lib/lib/hook-cost.sh"
# AW_HOOK_CALL=<sid>:<pid>:<t0> for the hook (the judge ties a decision row to this call), only while records are on; an
# inherited one is never passed on.
_have_lib=0
# shellcheck source=../lib/hook-cost.sh
if [ -f "$_lib" ] && . "$_lib" 2> /dev/null; then _have_lib=1; aw_hook_cost_call "$_sid" "$_t0"; fi
if [ "$_have_lib" = 1 ] && [ -n "${AW_HOOK_CALL:-}" ]; then export AW_HOOK_CALL; else unset AW_HOOK_CALL; fi
_call="${AW_HOOK_CALL:-}"

_rc="" _ob="" _eb="" _pid=""
exec 8>&1 9>&2
exec 6< <(
  exec 5>&1
  {
    printf '%s' "$_in" 2> /dev/null 5>&- 7>&- 8>&- 9>&- \
      | {
        printf 'p %s\n' "${BASHPID:-$(exec sh -c 'echo "$PPID"')}" >&5
        exec "$_script" "$@" 2>&7 5>&- 7>&- 8>&- 9>&-
      } \
      | { LC_ALL=C; _slurp _x; printf '%s' "$_x" >&8; printf 'o %s\n' "${#_x}" >&5; } 7>&-
    printf 'r %s\n' "${PIPESTATUS[1]}" >&5
  } 7>&1 | { LC_ALL=C; _slurp _x; printf '%s' "$_x" >&9; printf 'e %s\n' "${#_x}" >&5; }
)
while IFS= read -r _l <&6; do
  case "$_l" in
    'p '*) _pid="${_l#p }" ;;
    'r '*) _rc="${_l#r }" ;;
    'o '*) _ob="${_l#o }" ;;
    'e '*) _eb="${_l#e }" ;;
  esac
done
exec 6<&- 8>&- 9>&-
case "$_rc" in '' | *[!0-9]*) _rc=1 ;; esac

if [ "$_have_lib" = 1 ]; then
  AW_HOOK_PROVIDER=claude aw_hook_cost_record "$_id" "$_ev" "$_sid" "$_rc" "$_t0" "$_ob" "$_eb" "$_call"
fi
exit "$_rc"
