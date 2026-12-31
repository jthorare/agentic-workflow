#!/usr/bin/env bash
# scripts/ci/ws2-verify.sh — checks the head of one pull request in its own detached worktree and prints one JSON receipt.
# The ws-guardrails-build board runs it from a trusted main checkout (design af-ws2-guardrails-build, Ph0).
#
#   scripts/ci/ws2-verify.sh --pr <owner/repo#number or its URL> [--time-limit <seconds>]
#
# stdout holds the receipt and nothing else, one line:
#   {"sha":"<40 hex>","passed":true|false,"failedStep":"<name>"|null,"log":"<path>"}
# When the head could not be fetched or checked out, "sha" is null, or the sha that could not be checked out, and "passed" is false.
# What the pull request's own code prints goes to the log and to stderr, never to stdout, and stdout is closed for it.
#
# The time limit (default 2400) stays under the board's 45 minutes: at the limit the step is stopped and the receipt still
# names it, as "<step> (time limit)". It counts the wait for a heavy slot.
#
# Steps, in order; the first that fails ends the run: build, format, verify-packages, npm-ci, then each command of the gate-checks
# part of scripts/ci/full-run.json (sync-rules, check-env-example, check-deps, check-rules, ...), architecture-tests, golden-contract-tests, then the affected suites (codeindex-tests, judge-tests, generators-tests when the
# project exists, scaffold-unit, check-deps-unit, check-deps-suite, and judge-aot-smoke when src/Judge changed).
# This script, heavy.sh and full-run.json come from the checkout it lives in. The checks themselves (check-deps.mjs and the rest) are the
# pull request's copies, since a pull request may change them. This is not a sandbox: the code runs as the user.
#
# The worktree is $AW_STATE_DIR/ws2-board/verify-<number>-<pid>, removed at exit; one whose process is gone (a killed run) is
# removed by the next run. Logs stay in $AW_STATE_DIR/ws2-board/logs. The caller's checkout is never written.
# Exit: 0 passed, 1 a step failed, 2 usage, or the head could not be fetched or checked out.
#
# One { } block, so bash has parsed all of it before an update of the file can reach a run.
{
set -uo pipefail
exec 3>&1 1>&2 # stdout is the receipt's alone from here on

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"
BOARD="${AW_STATE_DIR:-$HOME/.agentic-workflow}/ws2-board"
say() { echo "ws2-verify: $*" >&2; }
usage() { [ $# -eq 0 ] || say "$*"; echo "usage: scripts/ci/ws2-verify.sh --pr <owner/repo#number or its URL> [--time-limit <seconds>]" >&2; exit 2; }

LIMIT=2400
[ "${1:-}" = --pr ] && { [ $# -eq 2 ] || { [ $# -eq 4 ] && [ "$3" = --time-limit ]; }; } || usage
[ $# -eq 2 ] || LIMIT="$4"
[[ "$LIMIT" =~ ^[1-9][0-9]{0,5}$ ]] || usage "not a number of seconds: $LIMIT"
[[ "$2" =~ ^(https://github\.com/)?([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)(#|/pull/)([1-9][0-9]*)$ ]] || usage "not a pull request: $2"
SLUG="${BASH_REMATCH[2]}" NUM="${BASH_REMATCH[4]}"
command -v jq > /dev/null || { say "jq is missing"; exit 2; }

TREE="$BOARD/verify-$NUM-$$" REFS="refs/ws2-verify/$NUM-$$"
LOG="$BOARD/logs/verify-$NUM-$(date -u +%Y%m%dT%H%M%SZ)-$$.log"
OUT="$LOG.step" SHA="" child="" timer="" current=checkout
mkdir -p "$BOARD/logs" && : > "$LOG" || { say "can't write $LOG"; exit 2; }

git_root() { git -C "$ROOT" "$@" 3>&-; }
drop_tree() { # dir: one of this script's own worktrees, build output and all
  [ -e "$1" ] || return 0
  git_root worktree remove --force "$1" 2> /dev/null || rm -rf "$1"
}
drop_refs() { git_root update-ref -d "$1/head"; git_root update-ref -d "$1/base"; }
cleanup() {
  [ -z "$timer" ] || kill "$timer" 2> /dev/null
  drop_tree "$TREE"
  rm -f "$OUT"
  drop_refs "$REFS"
}
# heavy stops its own job on TERM, so the child gets it and is waited for before the tree goes.
stop() { trap '' INT TERM HUP USR1; [ -z "$child" ] || { kill -TERM "$child" 2> /dev/null; wait "$child" 2> /dev/null; }; exit "$1"; }
trap cleanup EXIT
trap 'stop 130' INT
trap 'stop 143' TERM HUP
trap 'say "time limit of $LIMIT s reached in $current"; receipt false "$current (time limit)"; stop 1' USR1

receipt() { # passed, failed step or ""
  jq -cn --arg sha "$SHA" --argjson passed "$1" --arg step "$2" --arg log "$LOG" \
    '{sha: (if $sha == "" then null else $sha end), passed: $passed, failedStep: (if $step == "" then null else $step end), log: $log}' >&3
}
setup_failed() { say "$2"; echo "$2" >> "$LOG"; receipt false "$1"; exit 2; }

for old in "$BOARD"/verify-*-*; do
  [ -d "$old" ] || continue
  pid="${old##*-}"
  case "$pid" in '' | *[!0-9]*) continue ;; esac
  kill -0 "$pid" 2> /dev/null || { say "removing the worktree of a killed run: $old"; drop_tree "$old"; drop_refs "refs/ws2-verify/${old##*/verify-}"; }
done
perl -e 'sleep shift; kill USR1 => shift' "$LIMIT" $$ > /dev/null 2>&1 < /dev/null 3>&- &
timer=$!

shopt -s nocasematch
url="$(git_root remote get-url origin)"
[[ "${url%.git}" == *[:/]"$SLUG" ]] || setup_failed fetch "origin ($url) is not $SLUG"
shopt -u nocasematch
git_root fetch --quiet --no-tags --no-write-fetch-head origin "+refs/pull/$NUM/head:$REFS/head" "+refs/heads/main:$REFS/base" \
  || setup_failed fetch "can't fetch the head of $SLUG#$NUM"
SHA="$(git_root rev-parse --verify "$REFS/head^{commit}")"
[[ "$SHA" =~ ^[0-9a-f]{40}$ ]] || { SHA=""; setup_failed fetch "the head of $SLUG#$NUM is no commit"; }
git_root worktree add --quiet --detach "$TREE" "$SHA" || setup_failed checkout "can't check out $SHA in $TREE"
git_root diff --quiet "$REFS/base...$REFS/head" -- src/Judge
case $? in 0) judge_changed=0 ;; 1) judge_changed=1 ;; *) setup_failed checkout "can't compare $SHA with main" ;; esac

GATE_CHECKS="$(jq -er '.parts[] | select(.name == "gate-checks").run | split(" && ")[]' "$ROOT/scripts/ci/full-run.json")" \
  || setup_failed checkout "no gate-checks part in $ROOT/scripts/ci/full-run.json"

# The output goes to a file first: a build server left behind would keep a pipe open and hang the run.
step() { # name, command...
  local name="$1" rc began=$SECONDS; shift
  say "$name: $*"
  printf '\n== %s: %s\n' "$name" "$*" >> "$LOG"
  (cd "$TREE" && exec "$@") > "$OUT" 2>&1 < /dev/null 3>&- &
  child=$! current="$name"
  wait "$child"; rc=$?
  child=""
  cat "$OUT" >> "$LOG"; cat "$OUT" >&2
  say "$name: exit $rc after $((SECONDS - began))s"
  [ "$rc" -eq 0 ] || { receipt false "$name"; exit 1; }
}
heavy() { local name="$1"; shift; step "$name" bash "$ROOT/scripts/heavy.sh" "$@"; }
# The heavy lane runs by hand only (AGENTS.md, Merge Gate).
suite() { heavy "$1" dotnet test --no-build --project "tests/$2" --filter-not-trait Lane=heavy; }

heavy build dotnet build AgenticWorkflow.slnx -warnaserror -p:RestoreLockedMode=true
heavy format dotnet format AgenticWorkflow.slnx --verify-no-changes --no-restore
heavy verify-packages bash scripts/dotnet-verify-packages.sh
step npm-ci npm ci --prefix scripts --ignore-scripts --no-audit --no-fund
while IFS= read -r cmd; do
  name="$(grep -oE '[A-Za-z0-9_-]+\.(sh|mjs)' <<< "$cmd" | head -1)"
  step "${name%.*}" bash -c "$cmd"
done <<< "$GATE_CHECKS"
suite architecture-tests Aw.Architecture.Tests
heavy golden-contract-tests dotnet test --no-build --project tests/Aw.Sindri.Ui.Tests --filter-class '*.GoldenContractTests'
suite codeindex-tests Aw.CodeIndex.Tests
suite judge-tests Aw.Judge.Tests
[ ! -d "$TREE/tests/Aw.Generators.Tests" ] || suite generators-tests Aw.Generators.Tests
step scaffold-unit node scripts/tests/scaffold.unit.mjs
step check-deps-unit node scripts/tests/check-deps.unit.mjs
step check-deps-suite bash scripts/tests/check-deps.test.sh
[ "$judge_changed" = 0 ] || heavy judge-aot-smoke bash src/Judge/aot-smoke/run.sh

receipt true ""
exit 0
}
