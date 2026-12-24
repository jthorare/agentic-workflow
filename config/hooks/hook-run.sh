#!/usr/bin/env bash
# config/hooks/hook-run.sh <id> <script> [args...] — the Claude Code cost wrapper (issue 4256, docs/hooks/hook-costs.md).
#
# The installers put it in front of the wrapped Claude hooks only (aw_hook_cost_wrapped in
# config/hooks/adapters/install-lib.sh): `<hooks>/hook-run.sh aw:done-gate <hooks>/done-gate.sh # aw:done-gate`. The
# Bash safety group is never wrapped. It reads stdin once, runs <script> with that text on stdin, passes the script's
# stdout, stderr and exit code through unchanged, then appends one record through <hooks>/lib/hook-cost.sh: ids, counts
# and codes only. While records are on, the script sees AW_HOOK_CALL=<sid>:<pid>:<t0>, the same id the record's "call"
# holds. A missing script still exits 127 (bash 3.2's `exec` says 126, so the wrapper tests for the script first). With the lib missing it only passes the call through. No set -e: nothing here
# may change the hook's result. A wrapped hook redirects its background jobs: the wrapper returns when the hook's stdout and
# stderr end, so an unredirected `&` holds it (a TERM or INT still ends it). Not a hook itself: it prints nothing of its own. bash 3.2 compatible.
#
# Pipes only, never a temp file (issue 4621): a full or unwritable TMPDIR can't empty the hook's output. The script
# runs inside one process substitution whose stdout is a small result pipe (fd 6 here, fd 5 inside):
#   stdin text -> script -> stdout -> a reader that prints it to the real stdout (fd 8) and reports `o <bytes>`
#                        -> stderr -> a reader that prints it to the real stderr (fd 9) and reports `e <bytes>`
# plus `p <pid>` (the script's pid) and `r <exit code>`. The wrapper returns when that pipe ends, so the readers have
# printed everything. Each reader holds its stream until the stream ends, then prints it once. A NUL byte in the
# payload or in the output is dropped on bash 4.1+ (bash can't hold one); on bash 3.2 the read stops at the NUL and the rest of
# that stream is lost. Everything else passes byte for byte.

_t0="${EPOCHREALTIME:-}"
_id="${1:-}"
_script="${2:-}"
[ $# -ge 2 ] && shift 2 || shift $#
[ -n "$_id" ] || { _id="${_script##*/}"; _id="${_id%.sh}"; }
# _slurp <var>: all of stdin into <var>. `read -N` (bash 4.1+) reads a pipe in blocks; `read -d ''` reads it one
# byte per call (0.35 s for 1 MiB) and is the bash 3.2 fallback. Under LC_ALL=C a byte is a character, so bytes that
# are no valid text in the caller's locale pass too.
if [ "${BASH_VERSINFO[0]:-3}" -gt 4 ] || { [ "${BASH_VERSINFO[0]:-3}" = 4 ] && [ "${BASH_VERSINFO[1]:-0}" -ge 1 ]; }; then
  _slurp() { IFS= read -r -N 2147483647 "$1" || true; }
else
  _slurp() { IFS= read -r -d '' "$1" || true; }
fi
# LC_ALL=C for the read and the two matches only; the script runs with the caller's LC_ALL.
_lc_set="${LC_ALL+x}" _lc="${LC_ALL-}"
LC_ALL=C
_in=""
# A closed stdin reads as an empty payload; read's own "Bad file descriptor" line is not the hook's stderr (issue 4621).
_slurp _in 2> /dev/null

_re_ev='"hook_event_name"[[:space:]]*:[[:space:]]*"([^"]*)"'
_re_sid='"session_id"[[:space:]]*:[[:space:]]*"([^"]*)"'
_ev="" _sid=""
[[ $_in =~ $_re_ev ]] && _ev="${BASH_REMATCH[1]}"
[[ $_in =~ $_re_sid ]] && _sid="${BASH_REMATCH[1]}"
if [ -n "$_lc_set" ]; then LC_ALL="$_lc"; else unset LC_ALL; fi
case "${BASH_SOURCE[0]}" in */*) _lib="${BASH_SOURCE[0]%/*}" ;; *) _lib=. ;; esac
_lib="$_lib/lib/hook-cost.sh"
# AW_HOOK_CALL=<sid>:<pid>:<t0> for the hook (the judge ties a decision row to this call), only while records are on; an
# inherited one is never passed on.
_have_lib=0
# shellcheck source=../lib/hook-cost.sh
if [ -f "$_lib" ] && . "$_lib" 2> /dev/null; then _have_lib=1; aw_hook_cost_call "$_sid" "$_t0"; fi
if [ "$_have_lib" = 1 ] && [ -n "${AW_HOOK_CALL:-}" ]; then export AW_HOOK_CALL; else unset AW_HOOK_CALL; fi
# The opt-in budget skip (aw_hook_cost_skip in lib/hook-cost.sh, docs/hooks/hook-costs.md "Budget skip"): an advisory
# hook that is over a budget in this session, with enforce set to skip, is not run. The lib wrote the record and the
# failopen `budget-skip` row; exit 0 and print nothing. Never true for a hook that is not on the lib's advisory list.
if [ "$_have_lib" = 1 ] && declare -F aw_hook_cost_skip > /dev/null \
  && AW_HOOK_PROVIDER=claude aw_hook_cost_skip "$_id" "$_ev" "$_sid" "$_t0" "${AW_HOOK_CALL:-}"; then
  exit 0
fi
_call="${AW_HOOK_CALL:-}"

# TERM (the host's timeout kill) and INT go on to the script, so its own trap runs; the wrapper then ends with the
# script and exits with what it returned, 143 or 130 when the signal ended it. A signal that comes before the script's
# pid is known is sent once it is. A signal after the script has exited ends the wrapper at once (`_gone`). The shells between the wrapper and the script only note a signal (`trap :`), so a
# signal sent to the whole process group still leaves the exit code and the record.
# What Claude Code does at a UserPromptSubmit hook timeout (measured on 2.1.333, issue 4621; other events untested):
# TERM to the whole process group of the `sh -c` that runs the command line, never INT, then a KILL about 1.4 s later
# (inferred: the heartbeat of a hook that traps every other signal stops with nothing trapped). It drops whatever the hook
# prints after the TERM, so a timeout fails open. On bash 3.2 a process substitution starts with INT and QUIT ignored, the script inherits
# that, and a shell can't trap a signal ignored at its start: there only TERM reaches the script's trap.
_rc="" _ob="" _eb="" _pid="" _sig="" _insig=""
# Once the script has exited and only a background child holds its streams, there is nothing left to forward to: the
# trap writes the record and exits 143 / 130 at once (`_gone`), so the host's kill is not outlasted by that child.
_gone() {
  [ -n "$_pid" ] && ! kill -0 "$_pid" 2> /dev/null || return 1
  [ "$_have_lib" != 1 ] || AW_HOOK_PROVIDER=claude aw_hook_cost_record "$_id" "$_ev" "$_sid" "$1" "$_t0" "" "" "$_call"
  exit "$1"
}
# _line <report>: one line of the result pipe (p script pid, r exit code, o stdout bytes, e stderr bytes).
_line() {
  case "$1" in
    'p '*)
      _pid="${1#p }"
      case "$_pid" in '' | *[!0-9]*) _pid="" ;; esac
      [ -z "$_sig" ] || [ -z "$_pid" ] || kill "-$_sig" "$_pid" 2> /dev/null
      ;;
    'r '*) _rc="${1#r }" ;;
    'o '*) _ob="${1#o }" ;;
    'e '*) _eb="${1#e }" ;;
  esac
}
# _signal <name> <code>: forward the signal to the script. If the script ends and its result still doesn't come (a background
# child of it holds its stdout open, as bash 3.2 leaves it when a hook redirects a `&` job), stop waiting for those streams after 1 s (with no exit code yet,
# end with the signal's code) instead of waiting for that child. A script that traps the signal and takes longer than 2 s to end is left to the read loop.
# A second signal that lands while `_signal` runs is dropped: it would end the wrapper with 143 over the script's own exit code
# and write a second record. One that comes after `_signal` went back to the read loop is forwarded.
_signal() {
  [ -z "$_insig" ] || return 0
  _insig=1
  _sig="$1"
  _gone "$2" || [ -z "$_pid" ] || kill "-$1" "$_pid" 2> /dev/null
  [ -n "$_pid" ] || { _insig=""; return 0; }
  local i=0 l
  while kill -0 "$_pid" 2> /dev/null; do
    [ "$i" -lt 40 ] || { _insig=""; return 0; }
    sleep 0.05; i=$((i + 1))
  done
  while IFS= read -r -t 1 l <&6; do _line "$l"; done
  case "$_rc" in '' | *[!0-9]*) _gone "$2" ;; esac
  # The script's exit code is known: end here as the code after the read loop does. (The interrupted `read` of that loop would
  # go on waiting for the held stream.)
  [ "$_have_lib" != 1 ] || AW_HOOK_PROVIDER=claude aw_hook_cost_record "$_id" "$_ev" "$_sid" "$_rc" "$_t0" "$_ob" "$_eb" "$_call"
  exit "$_rc"
}
trap '_signal TERM 143' TERM
trap '_signal INT 130' INT
# A missing script is 127 on every bash; bash 3.2's `exec` of one exits 126, so test first. A script that exists but can't run stays 126.
_found=1
if [[ $_script == */* ]]; then [ -e "$_script" ] || _found=0; else command -v "$_script" > /dev/null 2>&1 || _found=0; fi
exec 8>&1 9>&2
exec 6< <(
  trap : TERM INT
  exec 5>&1
  {
    trap : TERM INT
    printf '%s' "$_in" 2> /dev/null 5>&- 7>&- 8>&- 9>&- \
      | {
        printf 'p %s\n' "${BASHPID:-$(exec sh -c 'echo "$PPID"')}" >&5
        [ "$_found" = 1 ] || { printf '%s: No such file or directory\n' "$_script" >&7; exit 127; }
        exec "$_script" "$@" 2>&7 5>&- 7>&- 8>&- 9>&-
      } \
      | { trap : TERM INT; LC_ALL=C; _slurp _x; printf '%s' "$_x" >&8; printf 'o %s\n' "${#_x}" >&5; } 7>&-
    printf 'r %s\n' "${PIPESTATUS[1]}" >&5
  } 7>&1 | { trap : TERM INT; LC_ALL=C; _slurp _x; printf '%s' "$_x" >&9; printf 'e %s\n' "${#_x}" >&5; }
)
while IFS= read -r _l <&6; do _line "$_l"; done
_pid=""
exec 6<&- 8>&- 9>&-
case "$_rc" in
  '' | *[!0-9]*) case "$_sig" in TERM) _rc=143 ;; INT) _rc=130 ;; *) _rc=1 ;; esac ;;
esac

if [ "$_have_lib" = 1 ]; then
  AW_HOOK_PROVIDER=claude aw_hook_cost_record "$_id" "$_ev" "$_sid" "$_rc" "$_t0" "$_ob" "$_eb" "$_call"
fi
exit "$_rc"
