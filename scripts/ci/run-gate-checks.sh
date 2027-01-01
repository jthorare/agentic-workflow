#!/usr/bin/env bash
# scripts/ci/run-gate-checks.sh — run the checks of scripts/ci/gate-checks.json side by side. CI's gate job calls it.
#
# Usage: [BASE=<sha>] [HEAD=<sha>] [EVENT_NAME=<event>] scripts/ci/run-gate-checks.sh [--jobs N] [--list FILE]
#   BASE        the commit to compare with; empty or all zeros is no base, and the checks that need one are skipped by name
#   HEAD        the pull request's or merge group's head commit
#   EVENT_NAME  pull_request or merge_group also runs the checks that are only for those
#   --jobs N    how many at once (default: the CPU count)
# Prints one line per check (pass, warn, skip or FAIL, its name, seconds), then the output of each warned or failed one.
# Exit: 0 no check failed, 1 one did, 2 a usage error or a list that can't be read.
# Needs jq and, for the schema checks, `npm ci --prefix scripts`. Bash 3.2 compatible: xargs -P is the pool.
set -uo pipefail
SELF="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/$(basename "${BASH_SOURCE[0]}")"
ROOT="$(cd "$(dirname "$SELF")/../.." && pwd)"
die() { echo "run-gate-checks: $*" >&2; exit 2; }

# The pool's worker: one check, its output and its "<exit code> <seconds>" in the work folder.
if [ "${1:-}" = --run-one ]; then
  cd "$ROOT" || exit 2
  started=$SECONDS
  bash -c "$(jq -r --arg n "$4" '.checks[] | select(.name == $n) | .run' "$3")" > "$2/$4.log" 2>&1 < /dev/null
  echo "$? $((SECONDS - started))" > "$2/$4.rc"
  exit 0
fi

list="$ROOT/scripts/ci/gate-checks.json"
jobs="$(getconf _NPROCESSORS_ONLN 2> /dev/null || echo 4)"
while [ $# -gt 0 ]; do
  case "$1" in
    --jobs) [ $# -ge 2 ] || die "--jobs needs a number"; jobs="$2"; shift 2 ;;
    --list) [ $# -ge 2 ] || die "--list needs a file"; list="$2"; shift 2 ;;
    *) die "usage: run-gate-checks.sh [--jobs N] [--list FILE]" ;;
  esac
done
case "$jobs" in '' | 0 | *[!0-9]*) die "--jobs must be a positive number" ;; esac
command -v jq > /dev/null 2>&1 || die "jq is required"
jq -e '(.checks | type == "array" and length > 0)
  and all(.checks[]; (.name | type == "string" and test("^[a-z0-9-]+$")) and (.run | type == "string" and . != "") and (.needs == null or .needs == "base" or .needs == "pr"))
  and ((.checks | map(.name) | unique | length) == (.checks | length))' "$list" > /dev/null 2>&1 \
  || die "$list: want a list of checks, each with a name of its own, a run command and needs base or pr"

BASE="${BASE:-}"
case "$BASE" in *[!0]*) ;; *) BASE="" ;; esac
export BASE HEAD="${HEAD:-}"
event="${EVENT_NAME:-}"
pr=""
[ -z "$BASE" ] || [ -z "$HEAD" ] || case "$event" in pull_request | merge_group) pr=1 ;; esac

work="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-checks.XXXXXX")" || exit 2
trap 'find "$work" -delete' EXIT
jq -r '.checks[] | [.name, (.needs // "-"), (.warn // false | tostring)] | @tsv' "$list" > "$work/all"
while IFS=$'\t' read -r name needs _; do
  [ "$needs" = base ] && [ -z "$BASE" ] && continue
  [ "$needs" = pr ] && [ -z "$pr" ] && continue
  echo "$name"
done < "$work/all" > "$work/run"
xargs -P "$jobs" -n 1 bash "$SELF" --run-one "$work" "$list" < "$work/run"

failed="" shown=""
while IFS=$'\t' read -r name needs warn; do
  if ! grep -qxF -- "$name" "$work/run"; then
    if [ "$needs" = base ]; then why="no base commit to compare with"; else why="only on a pull request or merge group"; fi
    printf 'skip  %-22s %s\n' "$name" "$why"; continue
  fi
  rc="" secs="?"
  [ ! -f "$work/$name.rc" ] || read -r rc secs < "$work/$name.rc"
  if [ "$rc" = 0 ]; then printf 'pass  %-22s %ss\n' "$name" "$secs"; continue; fi
  shown="$shown $name"
  if [ "$warn" = true ]; then
    printf 'warn  %-22s %ss, exit %s\n' "$name" "$secs" "${rc:-unknown}"
    [ -z "${GITHUB_ACTIONS:-}" ] || echo "::warning title=Gate check $name::it found something; this step's log has the lines"
  else
    printf 'FAIL  %-22s %ss, exit %s\n' "$name" "$secs" "${rc:-unknown}"
    failed="$failed $name"
  fi
done < "$work/all"
for name in $shown; do
  echo
  echo "== $name: $(jq -r --arg n "$name" '.checks[] | select(.name == $n) | .run' "$list")"
  cat "$work/$name.log" 2> /dev/null
done
if [ -n "$failed" ]; then
  echo
  [ -z "${GITHUB_ACTIONS:-}" ] || echo "::error::gate checks failed:$failed"
  echo "run-gate-checks: failed:$failed"
  exit 1
fi
echo "run-gate-checks: no check failed in ${SECONDS}s"
