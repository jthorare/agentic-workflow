#!/usr/bin/env bash
# scripts/check-review-deps.sh: fails when /review can't run this repository's dependency check on a pull request.
#
# Usage: scripts/check-review-deps.sh [--root DIR]
#
# Runs skills/review/scripts/deps-check.sh the way a review does, with HEAD as the base. A refusal there (state error or
# absent) is only an "issue" in each review, so it went unnoticed for weeks: first check-deps had no {head} in
# .agentic-workflow/commands.json, then a tracked fixture symlink pointed out of the tree. A dependency rule that fails is an
# answer, so it passes here: the gate's own "deps" check reports it.
# Exit codes: 0 the check gives an answer, 1 it does not, 2 a tool error.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$HERE/.."
case "${1:-}" in
  "") ;;
  --root) root="${2:?--root needs a folder}" ;;
  *) echo "usage: check-review-deps.sh [--root DIR]" >&2; exit 2 ;;
esac

work="$(mktemp -d "${TMPDIR:-/tmp}/aw-review-deps.XXXXXX")"
trap 'rm -rf -- "$work"' EXIT
bash "$HERE/../skills/review/scripts/deps-check.sh" --repo "$root" --base HEAD --out "$work/deps.json" > /dev/null || exit 2
state="$(jq -r .state "$work/deps.json")"
case "$state" in
  pass | fail) echo "check-review-deps: ok (the checker answers: $state)" ;;
  *)
    jq -r '"check-review-deps: /review can'\''t run the dependency check (\(.reason_code)): \(.reason)", .output_tail' "$work/deps.json" >&2
    echo "Fix the cause, never the refusal: keep {head} in the check-deps entry of .agentic-workflow/commands.json, and make a fixture's symlink when the test runs (as tests/fixtures/sessions/proc-links.tsv does)." >&2
    exit 1 ;;
esac
