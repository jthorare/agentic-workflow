#!/usr/bin/env bash
# near-pairs.sh: the ids finding-id.sh gave back to a finding that is NOT on the saved finding's line (#5298).
#
#   near-pairs.sh <reviews/N.json> <head sha> <path> <id>@<line>...
#
# finding-id.sh pairs an open saved entry with a finding up to 3 lines away (more without a diff). Usually that is the
# same problem. But a problem fixed by hand, in another file, leaves its entry open on its old line, and a new finding
# next to it then gets its id and its posted thread. The lines can't tell the two apart, only the texts can.
# Pass the ids finding-id.sh printed for this run's findings on <path>, each with its finding's line (`<id>@` for none).
# When the texts show a different problem, run finding-id.sh once more for that finding only: the saved entry goes in as
# ID=LENS@-, and the ids that stay go in --seen. An answer that is already in --seen ends it: the two findings are
# one. Else run this script on the new answer alone. When that is a different problem too, take its entry out as well and
# make the call again. Step 7 of SKILL.md has the call. Never run the whole path again: without the saved commit that can
# move an id that was right.
# One JSON line per pair to compare, in the order given:
#   {"id", "saved_line", "line", "summary", "body"}
#   saved_line is the entry's line moved to the head (`finding-id.sh map`). It is null for an entry with no line, and for a
#   line the diff removed or changed. line is the finding's. summary and body are the SAVED texts.
# Not printed: a finding on the saved line, a new id, and an entry that is `addressed` or `stale` (it pairs on its exact
# line only), has `line_gone` (it never pairs) or has no `lens_id` (finding-id.sh matches it by its text).
#
# Run it in the checkout, like finding-id.sh. Reads git and the file, writes nothing.
# Exit: 0 ok, also with no pair; 2 usage or not a review file. Needs jq. Bash 3.2 safe.
set -euo pipefail

usage() { echo "usage: near-pairs.sh <reviews/N.json> <head sha> <path> <id>@<line>..." >&2; exit 2; }
[ $# -ge 4 ] && [ -f "$1" ] && [ -n "$2" ] && [ -n "$3" ] || usage
file="$1" head="$2" path="$3"; shift 3
for arg in "$@"; do [[ "$arg" =~ ^[^@]+@[0-9]*$ ]] || usage; done
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
from="$(jq -r '.commit_sha // empty' "$file")" || exit 2

for arg in "$@"; do
  id="${arg%@*}" line="${arg##*@}"
  entry="$(jq -c --arg p "$path" --arg id "$id" '[.reviewers[]?.issues[]? | select(.path == $p and .id == $id and .lens_id
    and .addressed != true and .stale != true and .line_gone != true)] | first // empty' "$file")" || exit 2
  [ -n "$entry" ] || continue
  at="$(jq -r '.line // empty' <<< "$entry")"
  if [ -n "$at" ]; then at="$(bash "$HERE/finding-id.sh" map "$path" "$at" --from "$from" --to "$head")"; fi
  if [ "$at" = "$line" ]; then continue; fi
  jq -c --arg at "$at" --arg line "$line" 'def num: if . == "" then null else tonumber end;
    {id, saved_line: ($at | num), line: ($line | num), summary, body}' <<< "$entry"
done
