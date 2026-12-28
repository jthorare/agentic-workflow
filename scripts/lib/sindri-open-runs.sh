#!/usr/bin/env bash
# scripts/lib/sindri-open-runs.sh — sourced by scripts/install-cs.sh: says, before a publish, which agent runs are open in
# Sindri, and asks or waits when the stop of the Sindri that runs would end them (#1000: a reinstall republished Sindri
# while an agent Step was running, serve died during the publish and the agent's result was stranded).
#
#   sindri_open_runs_guard <sindri-binary> [yes|no|unknown]
#   sindri_serve_keeps_agents <build dir of the running Sindri> <checkout>
#
# Since issue 6025 an agent session goes on when Sindri stops, and the next start watches it again. The Sindri that runs
# can be older than that: then its stop still ends every agent, once, at the first update. The guard's second argument says
# which one runs (sindri_serve_keeps_agents answers it); without it, or with anything but `yes`, the guard asks.
#
# Reads `<sindri-binary> agents --json` (read-only; it never starts the control plane). An open agent run is a session with a
# non-null `launch.instance`. Returns 0 to go on, 1 to stop (nothing was changed). Never aborts a `set -euo pipefail` caller.
#   - plane not running (exit 1, SND-API-001), or no open runs: return 0, silent.
#   - the read fails or does not parse: one warning line on stderr, return 0.
#   - open runs under a Sindri that keeps agents (`yes`): list them on stderr, say that they keep running, return 0. A
#     sandboxed session still ends with the stop, and so does every session under the profile's `launch.keepOnStop: false`;
#     the list can't tell them apart, so its last line says so.
#   - open runs under an older Sindri (`no`) or one it can't place (`unknown`): list them on stderr, then
#       AW_SINDRI_STOP_OK=1   go on (says so).
#       a terminal (stdin and stderr): 'go' goes on, 'wait' polls every ${AW_SINDRI_OPEN_RUNS_POLL:-30} s until none are open
#                             (or the plane is down), anything else returns 1.
#       no terminal           return 1.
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

# sindri_serve_keeps_agents <build dir> <checkout>: does the Sindri that runs from that build keep the agent sessions when
# it stops? Read from what the build says about itself, the `commit=` line of its build-info, never from the new build:
# `yes` when that commit holds the commit that made agents survive a stop (AW_SINDRI_KEEPS_AGENTS_SINCE, default the merge
# of issue 6025's change), `no` when it doesn't, `unknown` when it can't tell (no build folder, no build-info, a commit
# line that is no commit, or a checkout that lacks either commit). Always returns 0.
sindri_serve_keeps_agents() {
  local since="${AW_SINDRI_KEEPS_AGENTS_SINCE:-39fae38c6c948d6fccdeb9b07f9810b8bc1535d7}" commit=""
  if [ -n "${1:-}" ] && [ -f "$1/build-info" ]; then commit="$(sed -n 's/^commit=//p' "$1/build-info" | head -1)"; fi
  commit="${commit%-dirty}"
  case "$commit" in ''|*[!0-9a-f]*) echo unknown; return 0 ;; esac
  case "$since" in ''|*[!0-9a-f]*) echo unknown; return 0 ;; esac
  if ! git -C "$2" cat-file -e "$commit^{commit}" 2> /dev/null || ! git -C "$2" cat-file -e "$since^{commit}" 2> /dev/null; then
    echo unknown; return 0
  fi
  if git -C "$2" merge-base --is-ancestor "$since" "$commit" 2> /dev/null; then echo yes; else echo no; fi
  return 0
}

sindri_open_runs_guard() { # $1 = the sindri binary, $2 = yes|no|unknown: does the Sindri that runs keep agents when it stops
  local rows rc=0 n answer poll keeps="${2:-unknown}" why
  rows="$(_sindri_open_runs_read "$1")" || rc=$?
  case "$rc" in
    0) ;;
    2) return 0 ;;
    *) echo "sindri: couldn't read the open agent runs ($rows); going on" >&2; return 0 ;;
  esac
  [ -n "$rows" ] || return 0
  n="$(printf '%s\n' "$rows" | wc -l | tr -d ' ')"
  case "$keeps" in
    yes) why="; agents keep running when Sindri stops, and the next start watches them again:" ;;
    no) why=", and the Sindri that runs is older than the one that keeps agents running: its stop ends them:" ;;
    *) why=", and nothing says whether the Sindri that runs keeps agents running when it stops: its stop may end them:" ;;
  esac
  {
    echo "sindri: $n agent run(s) are open in Sindri$why"
    printf '%s\n' "$rows" | while IFS="$(printf '\t')" read -r ref inst lstate state; do
      echo "  $ref  $inst · $lstate  $state"
    done
    if [ "$keeps" = yes ]; then echo "  (a sandboxed session ends with the stop; 'sindri stop --agents' ends all of them)"; fi
  } >&2
  if [ "$keeps" = yes ]; then return 0; fi
  if [ "${AW_SINDRI_STOP_OK:-0}" = 1 ]; then
    echo "sindri: AW_SINDRI_STOP_OK=1: going on" >&2
    return 0
  fi
  if [ -t 0 ] && [ -t 2 ]; then
    printf "type 'go' to go on now, 'wait' to wait until they finish, anything else stops: " >&2
    answer=""
    read -r answer || true
    case "$answer" in
      go) return 0 ;;
      wait)
        poll="${AW_SINDRI_OPEN_RUNS_POLL:-30}"
        local last="$n"
        while :; do
          sleep "$poll"
          rc=0
          rows="$(_sindri_open_runs_read "$1")" || rc=$?
          if [ "$rc" -eq 2 ]; then return 0; fi
          if [ "$rc" -ne 0 ]; then echo "sindri: couldn't read the open agent runs ($rows); going on" >&2; return 0; fi
          [ -n "$rows" ] || return 0
          n="$(printf '%s\n' "$rows" | wc -l | tr -d ' ')"
          if [ "$n" != "$last" ]; then echo "sindri: $n agent run(s) still open" >&2; last="$n"; fi
        done
        ;;
      *) echo "stopped; nothing was changed" >&2; return 1 ;;
    esac
  fi
  echo "not a terminal: stopping. Let the runs finish, or set AW_SINDRI_STOP_OK=1 to go on anyway" >&2
  return 1
}
