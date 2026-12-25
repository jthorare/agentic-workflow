#!/usr/bin/env bash
# scripts/lib/sindri-open-runs.sh — sourced by scripts/install-cs.sh: says, before a publish, which agent runs are open in
# Sindri. It no longer asks and never stops the publish (issue 6025): an agent session goes on when Sindri stops, and the
# next start watches it again. Before that, a publish that stopped serve stranded the agent's result (#1000).
#
#   sindri_open_runs_guard <sindri-binary>
#
# Reads `<sindri-binary> agents --json` (read-only; it never starts the control plane). An open agent run is a session with a
# non-null `launch.instance`. Always returns 0. Never aborts a `set -euo pipefail` caller.
#   - plane not running (exit 1, SND-API-001), or no open runs: silent.
#   - the read fails or does not parse: one warning line on stderr.
#   - open runs: lists them on stderr and says that they keep running.
# A sandboxed session ends with a stop of Sindri, and so does every session under the profile's `launch.keepOnStop: false`;
# this list can't tell them apart, so its last line says so.
# A running code index build or embed is not listed: the next serve goes on from the files it had read (#5680).
# Bash 3.2 compatible (macOS /bin/bash).

# Prints the open runs as lines "<ref>\t<instance>\t<launch state>\t<state>" and returns 0; returns 2 when the plane is down
# (nothing printed) and 3 on any other failure (the reason on stdout).
_sindri_open_runs_read() { # $1 = sindri binary
  local out rc=0 rows
  out="$("$1" agents --json </dev/null 2>&1)" || rc=$?
  if [ "$rc" -ne 0 ]; then
    case "$out" in *SND-API-001*) return 2 ;; esac
    printf 'exit %s' "$rc"; return 3
  fi
  rows="$(printf '%s' "$out" | jq -r '.sessions[] | select(.launch.instance != null) | [.ref, .launch.instance, (.launch.state // "?"), .state] | @tsv' 2>/dev/null)" \
    || { printf 'not JSON'; return 3; }
  printf '%s' "$rows"
}

sindri_open_runs_guard() { # $1 = the sindri binary
  local rows rc=0 n
  rows="$(_sindri_open_runs_read "$1")" || rc=$?
  case "$rc" in
    0) ;;
    2) return 0 ;;
    *) echo "sindri: couldn't read the open agent runs ($rows); going on" >&2; return 0 ;;
  esac
  [ -n "$rows" ] || return 0
  n="$(printf '%s\n' "$rows" | wc -l | tr -d ' ')"
  {
    echo "sindri: $n agent run(s) are open in Sindri; agents keep running when Sindri stops, and the next start watches them again:"
    printf '%s\n' "$rows" | while IFS="$(printf '\t')" read -r ref inst lstate state; do
      echo "  $ref  $inst · $lstate  $state"
    done
    echo "  (a sandboxed session ends with the stop; 'sindri stop --agents' ends all of them)"
  } >&2
  return 0
}
