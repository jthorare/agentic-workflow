#!/usr/bin/env bash
# docs/teams/check-commits.sh [<base> [<head>]]: who made these commits? A note, it stops no push.
# It looks at <base>..<head>, by default origin/main..HEAD.
# It names each commit whose author or committer is not the public name with GitHub's no-reply address, that is signed,
# or that has a "...-by:" line with another address. It prints the commit and the place, never the name or the address that it found.
# Exit: 0 it looked, with or without notes, 2 usage, nothing to look at, or git failed. For bash 3.2 of macOS too.
set -uo pipefail
[ "$#" -le 2 ] || { echo "usage: docs/teams/check-commits.sh [<base> [<head>]]" >&2; exit 2; }
base=${1:-origin/main} head=${2:-HEAD}
mail=60298547+jthorare@users.noreply.github.com
me="jthorare <$mail>"
list=$(git rev-list "$base..$head" --) || exit 2
[ -n "$list" ] || { echo "check-commits: no commits in $base..$head" >&2; exit 2; }
bad=0 count=0
say() { echo "note: $(printf '%.12s' "$1"): $2"; bad=1; }
for sha in $list; do
  count=$((count + 1))
  raw=$(git cat-file commit "$sha") || exit 2
  headers=$(printf '%s\n' "$raw" | sed '/^$/,$d')
  body=$(printf '%s\n' "$raw" | sed '1,/^$/d')
  [ "$(printf '%s\n' "$headers" | sed -n 's/^author \(.*>\) .*/\1/p')" = "$me" ] || say "$sha" "author"
  [ "$(printf '%s\n' "$headers" | sed -n 's/^committer \(.*>\) .*/\1/p')" = "$me" ] || say "$sha" "committer"
  if printf '%s\n' "$headers" | grep -qE '^(gpgsig|gpgsig-sha256|mergetag) '; then say "$sha" "signature"; fi
  others=$(printf '%s\n' "$body" | grep -iE '^[[:space:]]*[a-z-]+-by:' | grep -vF "<$mail>" | grep -vF '<noreply@anthropic.com>') || others=""
  [ -z "$others" ] || say "$sha" "a \"...-by:\" line"
done
[ "$bad" = 1 ] || echo "check-commits: $count commits, no notes"
