#!/usr/bin/env bash
# Time the installed executable directly. The temporary Bash launcher and the
# Perl clock fallback on Bash 3.2 each add a process to the measured interval.
time_native_hook() {
  local hook="$1" input="$2" dest="$3" i
  local TIMEFORMAT='%3R' LC_ALL=C
  : > "$dest.seconds"
  for i in $(seq 1 50); do
    { time AW_HOOK_COST_DISABLE=1 "$AW_HOOK_BIN" pre-tool-use --provider claude --only "$hook" < "$input" > /dev/null 2>&1; } 2>> "$dest.seconds" || return 1
  done
  LC_ALL=C awk 'NF != 1 || $1 !~ /^[0-9]+[.][0-9]+$/ {exit 1} {printf "%.0f\n", $1 * 1000000} END {if (NR != 50) exit 1}' "$dest.seconds" > "$dest"
}
