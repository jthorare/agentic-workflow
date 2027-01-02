#!/usr/bin/env bash
# scripts/ci/pr-base.sh — the commit that a pull request's run diffs HEAD against.
#
# Usage: scripts/ci/pr-base.sh <event's base sha> <pull request's head sha>   (in the checkout of GitHub's merge commit, with its history)
#
# HEAD is GitHub's merge of the pull request into main. The base sha in the event can be older than that main, and then a diff against it
# also holds what main got in between: another pull request's lock file started a whole-solution run. The merge's first parent is the
# right base. It is taken only when HEAD is the merge of this very head and its main holds the event's base. Else the event's base stays,
# which can only add files to the diff. An empty base stays empty. Exit: 0.
set -euo pipefail
base="${1:-}" head="${2:-}"
if [ -n "$base" ] && [ -n "$head" ] \
   && [ "$(git rev-parse --verify -q 'HEAD^2' || true)" = "$head" ] \
   && git merge-base --is-ancestor "$base" 'HEAD^1' 2>/dev/null; then
  base="$(git rev-parse 'HEAD^1')"
fi
[ "$base" = "${1:-}" ] || echo "pr-base: main moved on, diffing against $base and not ${1:-}" >&2
printf '%s\n' "$base"
