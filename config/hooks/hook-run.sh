#!/usr/bin/env bash
# config/hooks/hook-run.sh <id> <script> [args...] — the Claude Code cost wrapper (issue 4256, docs/hooks/hook-costs.md).
#
# The installers put it in front of the wrapped Claude hooks only (aw_hook_cost_wrapped in
# config/hooks/adapters/install-lib.sh): `<hooks>/hook-run.sh aw:done-gate <hooks>/done-gate.sh # aw:done-gate`. The
# Bash safety group is never wrapped. It reads stdin once, runs <script> with that text on stdin (a here-string, so one
# newline is added at the end), passes the script's stdout, stderr and exit code through unchanged, then appends one
# record through <hooks>/lib/hook-cost.sh: ids, counts and codes only. While records are on, the script sees
# AW_HOOK_CALL=<sid>:<pid>:<t0>, the same id the record's "call" holds. A missing script still exits 127. With the lib
# missing, or a temp file it can't make, it only passes the call through. No set -e: nothing here may change the
# hook's result. Not a hook itself: it prints nothing of its own. bash 3.2 compatible.

_t0="${EPOCHREALTIME:-}"
_id="${1:-}"
_script="${2:-}"
[ $# -ge 2 ] && shift 2 || shift $#
[ -n "$_id" ] || { _id="${_script##*/}"; _id="${_id%.sh}"; }
IFS= read -r -d '' _in || true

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
# The opt-in budget skip (aw_hook_cost_skip in lib/hook-cost.sh, docs/hooks/hook-costs.md "Budget skip"): an advisory
# hook that is over a budget in this session, with enforce set to skip, is not run. The lib wrote the record and the
# failopen `budget-skip` row; exit 0 and print nothing. Never true for a hook that is not on the lib's advisory list.
if [ "$_have_lib" = 1 ] && declare -F aw_hook_cost_skip > /dev/null \
  && AW_HOOK_PROVIDER=claude aw_hook_cost_skip "$_id" "$_ev" "$_sid" "$_t0" "${AW_HOOK_CALL:-}"; then
  exit 0
fi
_call="${AW_HOOK_CALL:-}"

_tmp="${TMPDIR:-/tmp}"
_tmp="${_tmp%/}/aw-hook-run.$$.${RANDOM}${RANDOM}"
if ! (umask 077; set -C; : > "$_tmp.o" && : > "$_tmp.e") 2> /dev/null; then
  rm -f "$_tmp.o" "$_tmp.e" 2> /dev/null
  "$_script" "$@" <<< "$_in"
  exit $?
fi
"$_script" "$@" <<< "$_in" > "$_tmp.o" 2> "$_tmp.e"
_rc=$?
_out="" _err=""
IFS= read -r -d '' _out < "$_tmp.o"
IFS= read -r -d '' _err < "$_tmp.e"
rm -f "$_tmp.o" "$_tmp.e"
printf '%s' "$_out"
printf '%s' "$_err" >&2

if [ "$_have_lib" = 1 ]; then
  LC_ALL=C
  _ob=${#_out} _eb=${#_err}
  AW_HOOK_PROVIDER=claude aw_hook_cost_record "$_id" "$_ev" "$_sid" "$_rc" "$_t0" "$_ob" "$_eb" "$_call"
fi
exit "$_rc"
