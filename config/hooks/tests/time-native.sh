#!/usr/bin/env bash
# Time the installed executable directly. The temporary Bash launcher and the
# Perl clock fallback on Bash 3.2 each add a process to the measured interval.
time_native_hook() {
  local hook="$1" input="$2" dest="$3" count="${4:-50}" event="${5:-pre-tool-use}" expected="${6:-0}" i rc
  local TIMEFORMAT='%3R' LC_ALL=C
  : > "$dest.seconds"
  for ((i=0; i<count; i++)); do
    rc=0
    { time AW_HOOK_COST_DISABLE=1 "$AW_HOOK_BIN" "$event" --provider claude --only "$hook" < "$input" > /dev/null 2>&1; } 2>> "$dest.seconds" || rc=$?
    [ "$rc" = "$expected" ] || { echo "$hook returned $rc, expected $expected" >&2; return 1; }
  done
  LC_ALL=C awk -v count="$count" 'NF != 1 || $1 !~ /^[0-9]+[.][0-9]+$/ {exit 1} {printf "%.0f\n", $1 * 1000000} END {if (NR != count) exit 1}' "$dest.seconds" > "$dest"
}
