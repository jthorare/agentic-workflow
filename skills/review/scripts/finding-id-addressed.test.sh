#!/usr/bin/env bash
# Tests for finding-id.sh's --addressed list (#5173) outside the diff path that review-scripts.test.sh covers: the
# line-shift vote (no --from, or a --from the checkout doesn't have, as after a force push), the call without --run,
# and the Step 7 query of ../SKILL.md that builds the list from the state file.
# An addressed entry is a finding the state file holds as `addressed: true`. It pairs only with a finding on its exact
# line, so a live or a new finding next to it never takes its id.
# Builds one throwaway git repo under a temp dir and removes it on exit. No network, no gh.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-finding-id-addressed.XXXXXX")"
trap 'rm -r -f -- "$T"' EXIT
export GIT_CONFIG_NOSYSTEM=1 GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid

fails=0 passes=0
ok() { passes=$((passes + 1)); }
bad() { echo "FAIL: $*"; fails=$((fails + 1)); }
fid() { bash "$HERE/finding-id.sh" "$@" 2>/dev/null || echo "exit=$?"; }
# vote "SAVED..." "LINE..." [FLAG...]: every finding of lens x on a.sh, a call per line with the same --run, as
# "LINE:ID ...". SAVED holds the saved entries and the --addressed list. FLAG... goes in front of --run.
vote() {
  local saved="$1" lines="$2" runs="" got="" l
  shift 2
  for l in $lines; do runs="$runs x@$l"; done
  for l in $lines; do
    # shellcheck disable=SC2086 # saved and runs are lists of words
    got="$got $l:$(fid id a.sh x --line "$l" $saved "$@" --run $runs)"
  done
  printf '%s' "${got# }"
}
want() { # name, got, wanted
  if [ "$2" = "$3" ]; then ok; else bad "$1: got '$2', want '$3'"; fi
}

# --- the vote: no --from -----------------------------------------------------------------------------------------
# A new finding 1 line from an addressed entry. Before: the shift -1 paired 20 with s20 and 22 with s23, 2 pairs.
want "vote, new finding at 22 beside addressed s23, run 20 22" \
  "$(vote "s20=x@20 s23=x@23 --addressed s23" "20 22")" "20:s20 22:a-x"
# A new finding 1 line from an addressed entry, and an open entry far away. Before: 10 took s9.
want "vote, new finding at 10 beside addressed s9, run 10 30" \
  "$(vote "s9=x@9 s30=x@30 --addressed s9" "10 30")" "10:a-x 30:s30"
# A live finding that drifts toward the addressed entry keeps its own id.
want "vote, live finding drifts toward addressed s23, run 22" \
  "$(vote "s20=x@20 s23=x@23 --addressed s23" "22")" "22:s20"
# The addressed entry alone: 1 line off is a new id, never its id.
want "vote, only an addressed entry, run 21" "$(vote "s20=x@20 --addressed s20" "21")" "21:a-x"
# The open entries pick the shift. 6 lines added above: 27 is 1 line off addressed s20's moved line 26.
want "vote, shift 6, new finding at 27 beside addressed s20, run 16 27 36" \
  "$(vote "s10=x@10 s20=x@20 s30=x@30 --addressed s20" "16 27 36")" "16:s10 27:a-x 36:s30"
# An addressed entry never picks the shift: 22 minus 23 is not a candidate, so s20 stays on 20.
want "vote, addressed entry gives no shift, run 20 22 with s20 and s23 addressed" \
  "$(vote "s20=x@20 s23=x@23 s40=x@40 --addressed s23" "20 22 40")" "20:s20 22:a-x 40:s40"
# Guards. A finding on the addressed entry's line plus the winning shift is the fixed one flagged again.
want "vote guard, shift 6, addressed s20 flagged on its line, run 16 26 36" \
  "$(vote "s10=x@10 s20=x@20 s30=x@30 --addressed s20" "16 26 36")" "16:s10 26:s20 36:s30"
want "vote guard, shift 0, addressed s23 flagged on its line, run 20 23" \
  "$(vote "s20=x@20 s23=x@23 --addressed s23" "20 23")" "20:s20 23:s23"
# Every entry addressed: the shift is 0, and the exact line still pairs.
want "vote guard, only an addressed entry, run 20" "$(vote "s20=x@20 --addressed s20" "20")" "20:s20"
# An open entry picks the shift and pairs: 25 is s23 moved by 2, not addressed s20 moved by 5.
want "vote, open s23 on a shifted line beside addressed s20, run 25" "$(vote "s20=x@20 s23=x@23 --addressed s20" "25")" "25:s23"
# An empty list changes nothing.
want "vote guard, empty --addressed, run 22 25" "$(vote "s20=x@20 s23=x@23 --addressed" "22 25")" "22:s20 25:s23"
# One finding and one open entry: the vote takes the open entry's shift (-38), as it does with no addressed entry.
# The addressed entry 1 line away is not the answer.
want "vote, one open entry far away, run 22" "$(vote "s60=x@60 s23=x@23 --addressed s23" "22")" "22:s60"

# --- a --from the checkout doesn't have (a force push dropped the saved commit): the vote, same answers ------------
d="$T/fp" && mkdir -p "$d"
git -C "$d" init -q -b main . && git -C "$d" config commit.gpgsign false
seq 1 40 | sed 's/^/l/' >"$d/a.sh" && git -C "$d" add -A && git -C "$d" commit -q -m A
lost=0123456789abcdef0123456789abcdef01234567
want "unknown --from, new finding at 22 beside addressed s23, run 20 22" \
  "$(vote "s20=x@20 s23=x@23 --addressed s23" "20 22" --from "$lost" --to HEAD --repo "$d")" "20:s20 22:a-x"
want "unknown --from guard, addressed s23 flagged on its line, run 20 23" \
  "$(vote "s20=x@20 s23=x@23 --addressed s23" "20 23" --from "$lost" --to HEAD --repo "$d")" "20:s20 23:s23"
# With a real --from and --seen, as Step 7 calls it: two new findings beside addressed s9 get two ids, neither s9.
a="$(fid id a.sh x --line 8 s9=x@9 --addressed s9 --run x@8 x@11 --from HEAD --to HEAD --repo "$d")"
b="$(fid id a.sh x --line 11 s9=x@9 --addressed s9 --seen "$a@8" --run x@8 x@11 --from HEAD --to HEAD --repo "$d")"
want "diff path with --seen, new at 8 and 11 beside addressed s9" "$a $b" "a-x a-x-2"

# --- no --run (an old caller): the nearest free entry, an addressed one only on its exact line --------------------
want "no --run, line 22 between s20 and addressed s23" "$(fid id a.sh x --line 22 s20=x@20 s23=x@23 --addressed s23)" "s20"
want "no --run, line 22, only addressed s23" "$(fid id a.sh x --line 22 s23=x@23 --addressed s23)" "a-x"
want "no --run guard, line 23 on addressed s23" "$(fid id a.sh x --line 23 s20=x@20 s23=x@23 --addressed s23)" "s23"

# --- Step 7 of SKILL.md builds the list -------------------------------------------------------------------------
# The query is read out of SKILL.md, so the text an agent runs is the text under test. s9 is addressed on a.sh, s11 is
# open, and b-y is addressed on another path.
printf '%s\n' '{"reviewers":[{"issues":[{"path":"a.sh","id":"s9","lens_id":"x","line":9,"addressed":true},{"path":"a.sh","id":"s11","lens_id":"x","line":11,"addressed":false},{"path":"a.sh","id":"s15","lens_id":"x","line":15},{"path":"b.sh","id":"b-y","lens_id":"y","line":1,"addressed":true}]}]}' >"$T/state.json"
q="$(awk 'index($0, "addressed=\"$(jq -r --arg p \"<path>\" \x27") { on = 1 } on { print } on && index($0, "\x27 \"$R/") { exit }' "$HERE/../SKILL.md")"
q="${q#*\'}" q="${q%%\'*}"
if [ -n "$q" ]; then addressed="$(jq -r --arg p a.sh "$q" "$T/state.json" 2>&1 || true)"; else addressed="no addressed= query in SKILL.md"; fi
want "SKILL.md Step 7 addressed query" "$(printf '%s' "$addressed" | tr '\n' ' ')" "s9"
# And the call passes it right after the saved entries, before --seen.
# shellcheck disable=SC2016 # the text of the call, not an expansion
if grep -qF -- '$saved --addressed $addressed --seen' "$HERE/../SKILL.md"; then ok; else bad "SKILL.md Step 7 call: no '\$saved --addressed \$addressed --seen'"; fi
# The answer with the list the query built: the finding at 11 on a rewritten line never takes s9.
if [ "$addressed" = s9 ]; then
  # shellcheck disable=SC2086 # addressed is a list of words
  want "Step 7 list in the call, new finding at 10" "$(fid id a.sh x --line 10 s9=x@9 --addressed $addressed --run x@10 --from HEAD --to HEAD --repo "$d")" "a-x"
else bad "Step 7 list in the call: skipped, the query gave '$addressed'"; fi

echo "finding-id-addressed: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
