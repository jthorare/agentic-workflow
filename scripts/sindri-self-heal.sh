#!/usr/bin/env bash
# scripts/sindri-self-heal.sh — Tier-1 self-heal for a degraded Sindri (Boards spec PR 9 item 3, REQ-13).
#
# An agent, or the toolkit's scaffolding, runs it when Sindri looks degraded. It reads `sindri status --json` (and, with a
# repo, `sindri repo status <repo> --json`), then runs at most these three fixes, each at most 3 times:
#
#   sindri --headless              the control plane is not running
#   sindri views rebuild           the views stalled on an event
#   sindri repo onboard <repo>     <repo> is in the live profile but not onboarded yet
#
# The table HEAL_ALLOWED below is the whole allowlist. Nothing from the command line or from Sindri's answers becomes a
# command: the script picks one of the three by name. `sindri restart` and `sindri mcp register --apply` are never run.
# What it can't fix goes to Tier 2: `sindri self-heal draft` scrubs the failure with Aw.Redaction and writes a local
# draft under $AW_STATE_DIR/self-heal/drafts/ (never posted). An expected policy refusal (SND-AUTH-002 and the rest of
# SelfHealDraft.ExpectedRefusals) gets no draft.
#
# Guards:
#   AW_SINDRI_DISABLE=1               do nothing (exit 0, one line)
#   AW_SINDRI_SELF_HEAL_DEPTH >= 1    refuse (exit 3): a run never starts another; the script sets it to 1 for its children
#   $AW_STATE_DIR/self-heal.lock      a second run within 5 minutes of the last one exits 3 at once
#
# Usage: sindri-self-heal.sh [--repo <path>]
#        sindri-self-heal.sh --check <word...>   say whether the allowlist lets that command run (exit 0) or not (exit 3); runs nothing
# Exit:  0 healed or nothing to do, 1 still degraded (a draft is written unless the failure is an expected refusal),
#        2 usage, 3 refused (disabled is 0; lock, depth, or a command outside the allowlist)
set -uo pipefail

LOCK_SECONDS=300
MAX_TRIES=3
# The allowlist: the only command lines this script may run, after `sindri`. `<repo>` is the one argument slot.
HEAL_ALLOWED=("--headless" "views rebuild" "repo onboard <repo>")

say() { printf 'sindri-self-heal: %s\n' "$*" >&2; }

usage() {
  echo "usage: sindri-self-heal.sh [--repo <path>] | --check <word...>" >&2
  exit 2
}

# heal_allowed <word...>: 0 when the words are one of HEAL_ALLOWED (a <repo> slot takes any one word), else 1.
heal_allowed() {
  local entry want
  for entry in "${HEAL_ALLOWED[@]}"; do
    read -r -a want <<<"$entry"
    [ "${#want[@]}" -eq "$#" ] || continue
    local i=0 ok=1 word
    for word in "$@"; do
      if [ "${want[$i]}" != "<repo>" ] && [ "${want[$i]}" != "$word" ]; then ok=0; break; fi
      i=$((i + 1))
    done
    [ "$ok" -eq 1 ] && return 0
  done
  return 1
}

# heal <word...>: runs `sindri <words>` with the depth guard set, only when the allowlist names it. Output goes to
# $LAST_OUT and $LAST_ERR; the exit code is the command's (3 when refused).
heal() {
  if ! heal_allowed "$@"; then
    say "refused: 'sindri $*' is not one of the 3 self-heal commands"
    return 3
  fi
  say "running: sindri $*"
  AW_SINDRI_SELF_HEAL_DEPTH=1 sindri "$@" >"$LAST_OUT" 2>"$LAST_ERR"
}

# read_status: sets STATUS_RC and STATUS_JSON (empty when the answer is not JSON) from `sindri status --json`.
read_status() {
  STATUS_JSON="$(AW_SINDRI_SELF_HEAL_DEPTH=1 sindri status --json 2>"$STATUS_ERR")"
  STATUS_RC=$?
  if ! printf '%s' "$STATUS_JSON" | jq -e 'type == "object"' >/dev/null 2>&1; then STATUS_JSON=""; fi
}

# problem: sets PROBLEM to one word for what is wrong: down, views, repo, other or none. Only down, views and repo
# have a fix here. Not run in a subshell: it also sets STATUS_JSON and STATUS_RC for the draft.
problem() {
  read_status
  if [ -z "$STATUS_JSON" ]; then
    PROBLEM=down
  # A view stall on an event is what a rebuild fixes. A ledger that can't be read (stalledAt null) is the doctor's.
  elif printf '%s' "$STATUS_JSON" | jq -e '.views.stalled == true and .views.stalledAt != null' >/dev/null 2>&1; then
    PROBLEM=views
  elif [ -n "$REPO" ] && repo_needs_onboard; then
    PROBLEM=repo
  else
    case "$(printf '%s' "$STATUS_JSON" | jq -r '.health.word // "healthy"')" in
      healthy | rebuilding) PROBLEM=none ;;
      *) PROBLEM=other ;;
    esac
  fi
}

# repo_needs_onboard: 0 when `sindri repo status` names $REPO in the live profile (a name) but not onboarded.
repo_needs_onboard() {
  local answer
  answer="$(AW_SINDRI_SELF_HEAL_DEPTH=1 sindri repo status "$REPO" --json 2>/dev/null)"
  printf '%s' "$answer" | jq -e '.state == "not-onboarded" and (.name // "") != ""' >/dev/null 2>&1
}

# fix <problem>: up to MAX_TRIES of the one command for it; 0 once the problem is gone.
fix() {
  local what=$1 try
  for try in $(seq 1 "$MAX_TRIES"); do
    case "$what" in
      down) heal --headless ;;
      views) heal views rebuild ;;
      repo) heal repo onboard "$REPO" ;;
    esac
    LAST_RC=$?
    TRIES=$try
    [ "$LAST_RC" -eq 3 ] && return 3
    problem
    [ "$PROBLEM" != "$what" ] && return 0
  done
  return 1
}

# failure_text: what goes in the Tier-2 draft. Codes and sentences only, so the same failure hashes the same.
failure_text() {
  local fixed=$1
  if [ -n "$STATUS_JSON" ]; then
    printf 'sindri status: %s\n' "$(printf '%s' "$STATUS_JSON" | jq -r '.health.word // "unknown"')"
    printf '%s' "$STATUS_JSON" | jq -r '.health.problems[]? | "\(.code) \(.text)"'
  else
    printf 'sindri status --json: exit %s, no status\n' "$STATUS_RC"
    sed -n '1,20p' "$STATUS_ERR"
  fi
  if [ -n "$fixed" ]; then
    printf 'self-heal tried: %s (%s tries, last exit %s)\n' "$fixed" "$TRIES" "$LAST_RC"
    sed -n '1,20p' "$LAST_ERR"
  fi
}

# tier2 <tried>: writes the draft (or says why not) and exits 1.
tier2() {
  local text line
  text="$(failure_text "$1")"
  if line="$(printf '%s\n' "$text" | AW_SINDRI_SELF_HEAL_DEPTH=1 sindri self-heal draft 2>&1)"; then
    say "still degraded; $line"
  else
    say "still degraded; the draft was not written: $line"
  fi
  exit 1
}

REPO=""
CHECK=0
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) [ $# -ge 2 ] && [ -n "$2" ] || usage; REPO="$2"; shift 2 ;;
    --check) CHECK=1; shift; break ;;
    -h | --help) usage ;;
    *) usage ;;
  esac
done

if [ "$CHECK" -eq 1 ]; then
  [ $# -gt 0 ] || usage
  if heal_allowed "$@"; then echo "allowed: sindri $*"; exit 0; fi
  echo "refused: sindri $* (not one of: ${HEAL_ALLOWED[*]/#/sindri })"
  exit 3
fi

if [ "${AW_SINDRI_DISABLE:-}" = "1" ]; then
  echo "sindri-self-heal: AW_SINDRI_DISABLE=1, nothing to do"
  exit 0
fi

depth="${AW_SINDRI_SELF_HEAL_DEPTH:-0}"
if [ "$depth" != "0" ] && [ -n "$depth" ]; then
  say "refused: already inside a self-heal run (AW_SINDRI_SELF_HEAL_DEPTH=$depth)"
  exit 3
fi
export AW_SINDRI_SELF_HEAL_DEPTH=1

command -v sindri >/dev/null 2>&1 || { say "sindri is not on PATH; nothing to heal"; exit 1; }
command -v jq >/dev/null 2>&1 || { say "jq is not on PATH"; exit 2; }

STATE="${AW_STATE_DIR:-$HOME/.agentic-workflow}"
LOCK="$STATE/self-heal.lock"
mkdir -p "$STATE"
now="$(date +%s)"
if [ -f "$LOCK" ]; then
  last="$(head -n 1 "$LOCK" 2>/dev/null)"
  case "$last" in '' | *[!0-9]*) last=0 ;; esac
  age=$((now - last))
  if [ "$age" -ge 0 ] && [ "$age" -lt "$LOCK_SECONDS" ]; then
    say "refused: the last self-heal ran ${age}s ago; wait $((LOCK_SECONDS - age))s ($LOCK)"
    exit 3
  fi
  rm -f "$LOCK"
fi
if ! (set -o noclobber; printf '%s\n%s\n' "$now" "$$" >"$LOCK") 2>/dev/null; then
  say "refused: another self-heal took $LOCK just now"
  exit 3
fi

SCRATCH="$(mktemp -d "${TMPDIR:-/tmp}/aw-self-heal.XXXXXX")"
trap 'rm -rf "$SCRATCH"' EXIT
LAST_OUT="$SCRATCH/out" LAST_ERR="$SCRATCH/err" STATUS_ERR="$SCRATCH/status-err"
: >"$LAST_OUT"; : >"$LAST_ERR"; : >"$STATUS_ERR"
STATUS_JSON="" STATUS_RC=0 LAST_RC=0 TRIES=0 PROBLEM=""

# Each fix can uncover the next (down -> views -> repo), so the loop runs at most once per kind of problem.
for _ in 1 2 3; do
  problem
  what="$PROBLEM"
  case "$what" in
    none) say "Sindri is healthy"; exit 0 ;;
    other) tier2 "" ;;
  esac
  fix "$what"
  case $? in
    0) say "fixed: $what" ;;
    3) exit 3 ;;
    *) tier2 "$(case "$what" in down) echo "sindri --headless" ;; views) echo "sindri views rebuild" ;; repo) echo "sindri repo onboard $REPO" ;; esac)" ;;
  esac
done
problem
[ "$PROBLEM" = "none" ] && { say "Sindri is healthy"; exit 0; }
tier2 ""
