#!/usr/bin/env bash
# Tests for finding-id.sh's --addressed list (#5173) outside the diff path that review-scripts.test.sh covers: the
# line-shift vote (no --from, or a --from the checkout doesn't have, as after a force push), the call without --run,
# and the Step 7 query of ../SKILL.md that builds the list from the state file.
# An addressed entry is a finding the state file holds as `addressed: true`, whatever its outcome. It pairs
# only with a finding on its exact line, so a live or a new finding next to it never takes its id.
# Also near-pairs.sh and the `stale` entries of a finding fixed by hand (#5298).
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
# An addressed entry gives no shift for a finding off its line: 22 minus 23 is not a candidate, so s20 stays on 20.
want "vote, addressed entry gives no shift off its line, run 20 22 with s20 and s23 addressed" \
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

# --- an open and an addressed entry on one line: the open one wins, whatever their ids and their order (#5331) -------
# The open entry is s10 or s60, so its id sorts before addressed s23's or after it.
for o in s10 s60; do
  for saved in "$o=x@23 s23=x@23" "s23=x@23 $o=x@23"; do
    want "shared line, vote, open $o, saved $saved" "$(vote "$saved --addressed s23" "23")" "23:$o"
    want "shared line, vote with shift 6, open $o, saved $saved" "$(vote "s40=x@40 $saved --addressed s23" "29 46")" "29:$o 46:s40"
    want "shared line, diff path, open $o, saved $saved" "$(vote "$saved --addressed s23" "23" --from HEAD --to HEAD --repo "$d")" "23:$o"
    # shellcheck disable=SC2086 # saved is a list of words
    want "shared line, no --run, open $o, saved $saved" "$(fid id a.sh x --line 23 $saved --addressed s23)" "$o"
  done
done
# A second finding up to 3 lines above takes the open entry in the vote. The finding on the line then gets a new id and
# is posted. It had the addressed id, and that hid it.
want "shared line, vote, a finding 2 lines above too, run 17 19" "$(vote "s55=x@19 s48=x@19 s52=x@9 --addressed s48" "17 19")" "17:s55 19:a-x"
want "shared line, vote, a finding 1 line above too, run 14 15" "$(vote "s12=x@15 s15=x@15 s35=x@2 --addressed s12 s35" "14 15")" "14:s15 15:a-x"
# The closed id stays away from a shared line also when the open entry went to another finding.
want "shared line, no --run, open s55 already went to 17, finding at 19" "$(fid id a.sh x --line 19 s55=x@19 s48=x@19 --addressed s48 --seen s55@17)" "a-x"
want "shared line, diff path, open s55 already went to 17, finding at 19" \
  "$(fid id a.sh x --line 19 s55=x@19 s48=x@19 --addressed s48 --seen s55@17 --run x@17 x@19 --from HEAD --to HEAD --repo "$d")" "a-x"
want "shared line guard, an open entry of another lens on the line changes nothing" "$(fid id a.sh x --line 19 s55=y@19 s48=x@19 --addressed s48 --run x@19)" "s48"
want "shared line guard, two open entries and an addressed one, run 22 23" "$(vote "s10=x@23 s60=x@23 s23=x@23 --addressed s23" "22 23")" "22:s10 23:s60"
# Guard. Two open entries on one line: the id decides in the pairing, as before.
want "shared line guard, two open entries, vote" "$(vote "s60=x@23 s10=x@23 --addressed" "23")" "23:s10"

# --- the gap pairing of the diff path skips an addressed entry 1 line away (#5331) ------------------------------------
want "diff path, finding at 20 between addressed s19 and open s21" \
  "$(vote "s19=x@19 s21=x@21 --addressed s19" "20" --from HEAD --to HEAD --repo "$d")" "20:s21"
# The addressed entry is the nearer one, so it must not count in the score either.
want "diff path, finding at 20 between addressed s19 and open s22" \
  "$(vote "s19=x@19 s22=x@22 --addressed s19" "20" --from HEAD --to HEAD --repo "$d")" "20:s22"

# --- findings with no line: an addressed entry with no line pairs with nothing and is not counted (#5331) --------------
want "no line, addressed a-x first, one finding" "$(fid id a.sh x a-x=x@ a-x-2=x@ --addressed a-x --run x@)" "a-x-2"
want "no line, addressed a-x first, a finding at 5 gets a new id when the no-line finding has the open entry" \
  "$(fid id a.sh x --line 5 a-x=x@ a-x-2=x@ --addressed a-x --run x@ x@5)" "a-x-3"
want "no line, only an addressed entry" "$(fid id a.sh x a-x=x@ --addressed a-x --run x@)" "a-x-2"
# A bare saved id (a file from before #5134) has no lens id and no line: --addressed does not change it.
want "a bare saved id in --addressed is still matched by its text" "$(fid id a.sh x --line 5 a-x --addressed a-x --run x@5)" "a-x"

# --- Step 7 of SKILL.md builds the list -------------------------------------------------------------------------
# The query is read out of SKILL.md, so the text an agent runs is the text under test. On a.sh, s9 is fixed, s30 is
# rejected, s31 answered and s32 n/a: all four are addressed, and the list holds each of them (#5331). s11 is open, and
# b-y is addressed on another path.
printf '%s\n' '{"reviewers":[{"issues":[{"path":"a.sh","id":"s9","lens_id":"x","line":9,"addressed":true,"outcome":"fixed"},{"path":"a.sh","id":"s30","lens_id":"x","line":30,"addressed":true,"outcome":"rejected"},{"path":"a.sh","id":"s31","lens_id":"x","line":31,"addressed":true,"outcome":"answered"},{"path":"a.sh","id":"s32","lens_id":"x","line":32,"addressed":true,"outcome":"n/a"},{"path":"a.sh","id":"s11","lens_id":"x","line":11,"addressed":false},{"path":"a.sh","id":"s15","lens_id":"x","line":15},{"path":"b.sh","id":"b-y","lens_id":"y","line":1,"addressed":true}]}]}' >"$T/state.json"
STEP7_DOC="$HERE/../references/sprawl-and-merge.md"
q="$(awk 'index($0, "addressed=\"$(jq -r --arg p \"<path>\" \x27") { on = 1 } on { print } on && index($0, "\x27 \"$R/") { exit }' "$STEP7_DOC")"
q="${q#*\'}" q="${q%%\'*}"
if [ -n "$q" ]; then addressed="$(jq -r --arg p a.sh "$q" "$T/state.json" 2>&1 || true)"; else addressed="no addressed= query in $STEP7_DOC"; fi
want "SKILL.md Step 7 addressed query" "$(printf '%s' "$addressed" | tr '\n' ' ')" "s9 s30 s31 s32"
# And the call passes it right after the saved entries, before --seen.
# shellcheck disable=SC2016 # the text of the call, not an expansion
if grep -qF -- '$saved --addressed $addressed --seen' "$STEP7_DOC"; then ok; else bad "SKILL.md Step 7 call: no '\$saved --addressed \$addressed --seen'"; fi
# The answer with the list the query built: the finding at 11 on a rewritten line never takes s9.
if [ "${addressed%%[!a-z0-9]*}" = s9 ]; then
  # shellcheck disable=SC2086 # addressed is a list of words
  want "Step 7 list in the call, new finding at 10" "$(fid id a.sh x --line 10 s9=x@9 --addressed $addressed --run x@10 --from HEAD --to HEAD --repo "$d")" "a-x"
else bad "Step 7 list in the call: skipped, the query gave '$addressed'"; fi

# --- the reported chain: 3 reviews in one real repo (#5173, fuzz seed 100031 as a fixed case) -----------------------
# Run 1 at C1 flags lines 1, 16, 20 and 23 of an 80-line file and saves s1, s16, s20 and s23. /addressReview fixes
# s23 in another file, so its line stays, and C2 also adds 2 lines at the top. Run 2 at C2 reports the 3 live
# findings. Step 8 saves them at their new lines and moves the carried s23 with `map`. C3 rewrites the line of live
# finding s20, a partial fix. Run 3 at C3 calls `id` as Step 7 does: --addressed, --seen, --run, --from, --to, --repo.
# chain FROM TO "SAVED..." "LINE...": a call per line in the order given, each id added to --seen, as "LINE:ID ..."
# sorted by line. $CHAIN_ADDRESSED holds the --addressed words, so a run by hand can leave them out.
c="$T/chain" && mkdir -p "$c"
git -C "$c" init -q -b main . && git -C "$c" config commit.gpgsign false
seq 1 80 | sed 's/^/o/' >"$c/a.sh" && git -C "$c" add -A && git -C "$c" commit -q -m C1
C1="$(git -C "$c" rev-parse HEAD)"
{ printf 'b1\nb2\n'; cat "$c/a.sh"; } >"$c/a.new" && mv "$c/a.new" "$c/a.sh" && printf '# the fix for s23\n' >"$c/b.sh"
git -C "$c" add -A && git -C "$c" commit -q -m C2
C2="$(git -C "$c" rev-parse HEAD)"
awk 'NR == 22 { print "o20 partial fix"; next } { print }' "$c/a.sh" >"$c/a.new" && mv "$c/a.new" "$c/a.sh"
git -C "$c" add -A && git -C "$c" commit -q -m C3
C3="$(git -C "$c" rev-parse HEAD)"
CHAIN_ADDRESSED="${CHAIN_ADDRESSED---addressed s23}"
chain() {
  local from="$1" to="$2" saved="$3" lines="$4" runs="" seen="" got="" l id
  for l in $lines; do runs="$runs x@$l"; done
  for l in $lines; do
    # shellcheck disable=SC2086 # saved, the --addressed words, seen and runs are lists of words
    id="$(fid id a.sh x --line "$l" $saved $CHAIN_ADDRESSED --seen $seen --run $runs --from "$from" --to "$to" --repo "$c")"
    seen="$seen $id@$l" got="$got $l:$id"
  done
  # shellcheck disable=SC2086 # one LINE:ID per word
  printf '%s\n' $got | sort -t: -k1,1n | tr '\n' ' ' | sed 's/ $//'
}
# Run 2: the 3 live findings moved 2 lines down and keep their ids, in both call orders.
for order in "3 18 22" "22 18 3"; do
  want "chain run 2, call order $order" "$(chain "$C1" "$C2" "s1=x@1 s16=x@16 s20=x@20 s23=x@23" "$order")" "3:s1 18:s16 22:s20"
done
# Step 8: s23 is carried, and `map` moves its line 23 to 25. The others are saved at 3, 18 and 22.
s23="$(fid map a.sh 23 --from "$C1" --to "$C2" --repo "$c")"
want "chain step 8, carried s23 moves to" "$s23" "25"
saved3="s1=x@3 s16=x@18 s20=x@22 s23=x@$s23"
# Run 3, the report: s20's finding sits on its rewritten line 22, 3 lines from s23's line 25. It never gets s23.
# Its own entry is on a changed line, so it pairs with nothing (the rule of #5142), and the finding gets a new id.
for order in "3 18 22" "22 3 18"; do
  want "chain run 3, s20 on its rewritten line, call order $order" "$(chain "$C2" "$C3" "$saved3" "$order")" "3:s1 18:s16 22:a-x"
done
# Run 3 with a new finding at 27, 2 lines from s23's line: a new id.
for order in "3 18 27" "27 18 3"; do
  want "chain run 3, new finding 2 lines from s23, call order $order" "$(chain "$C2" "$C3" "$saved3" "$order")" "3:s1 18:s16 27:a-x"
done
# Run 3 with a finding on s23's exact line 25: the fixed finding flagged again. It gets s23 back, by design.
for order in "3 18 25" "25 3 18"; do
  want "chain run 3, finding on s23's own line, call order $order" "$(chain "$C2" "$C3" "$saved3" "$order")" "3:s1 18:s16 25:s23"
done

# --- the call order never changes a pair (#5413): an entry an earlier call took stays pinned to the finding on its line ------
# 10 sits on p10's line, so 13 is left with q12, 1 line away, and never takes r16, 3 lines away.
for order in "13 10 8" "8 10 13" "10 8 13" "10 13 8"; do
  want "pin on 10, call order $order" "$(CHAIN_ADDRESSED="" chain "$C1" "$C1" "p10=x@10 q12=x@12 r16=x@16 --addressed" "$order")" "8:a-x 10:p10 13:q12"
done

# --- a finding fixed by hand, in another file (#5298): nobody closes its entry, so it stays `addressed: false` ---------
# The state file goes through Step 7's own two queries, read out of SKILL.md, on a path with a space. Lines 1 to 80.
# K2 adds 2 lines at the top, so run 2 saved s20 at 22 and s40 at 42. The carried s23 sits at 25, and its problem is gone.
sq="$(awk 'index($0, "saved=\"$(jq -r --arg p \"<path>\" \x27") { on = 1 } on { print } on && index($0, "\x27 \"$R/") { exit }' "$STEP7_DOC")"
sq="${sq#*\'}" sq="${sq%%\'*}"
k="$T/hand" && p="my dir/a b.sh" && mkdir -p "$k/my dir"
git -C "$k" init -q -b main . && git -C "$k" config commit.gpgsign false
{ printf 'b1\nb2\n'; seq 1 80 | sed 's/^/o/'; } >"$k/$p" && git -C "$k" add -A && git -C "$k" commit -q -m K2
K2="$(git -C "$k" rev-parse HEAD)"
{ printf 'b0\n'; cat "$k/$p"; } >"$k/new" && mv "$k/new" "$k/$p" && git -C "$k" commit -q -a -m K3
K3="$(git -C "$k" rev-parse HEAD)"
git -C "$k" checkout -q -b rewrite "$K2" && awk 'NR == 25 { print "o23 rewritten"; next } { print }' "$k/$p" >"$k/new" && mv "$k/new" "$k/$p" && git -C "$k" commit -q -a -m K4
K4="$(git -C "$k" rev-parse HEAD)"
# hand FILE FIELDS [MORE]: a state file at K2. FIELDS is JSON added to s23, MORE is further entries.
hand() {
  jq -n --arg p "$p" --arg sha "$K2" --argjson f "$2" --argjson more "${3:-[]}" '
    def e($id; $l): {id: $id, lens_id: "x", path: $p, line: $l, summary: "sum \($id)", body: "body\tof \($id)\nline 2", addressed: false};
    {commit_sha: $sha, reviewers: [{issues: ([e("s20"; 22), e("s23"; 25) + $f, e("s40"; 42)] + ($more | map(e(.id; .line) + .)))}]}' >"$1"
}
# one FILE HEAD LINE: one call of Step 7 for the finding of lens x on LINE. It reads the caller's lists saved, addressed,
# seen and runs, and --from is the file's commit_sha.
one() {
  # shellcheck disable=SC2086,SC2154 # lists of words, set by the caller
  fid id "$p" x --line "$3" $saved --addressed $addressed --seen $seen --run $runs --from "$(jq -r .commit_sha "$1")" --to "$2" --repo "$k"
}
# step7 FILE HEAD "LINE..." [ID...]: the first pass of Step 7, every finding of lens x, as "LINE:ID ...".
# ID... are saved ids whose problem is gone. With them, the near pairs follow: near-pairs.sh prints the pairs, and a pair
# of an ID... is a different problem. The line of SKILL.md that takes such ids out of `saved` is read out of it. A
# SKILL.md without that line runs the whole path again with the ids in --addressed, as before round 1 of #5420.
# shellcheck disable=SC2016 # the literal SKILL.md text
out_line="$(grep -F 'saved="$(for e in $saved; do' "$STEP7_DOC" | sed 's/^ *//' || true)"
step7() {
  local f="$1" head="$2" lines="$3" different saved addressed runs="" seen="" got="" l id fixed kept w again
  shift 3
  different=" $* "
  saved="$(jq -r --arg p "$p" "$sq" "$f")" addressed="$(jq -r --arg p "$p" "$q" "$f")"
  for l in $lines; do runs="$runs x@$l"; done
  for l in $lines; do id="$(one "$f" "$head" "$l")" seen="$seen $id@$l" got="$got $l:$id"; done
  if [ "$different" = "  " ]; then printf '%s' "${got# }"; return 0; fi
  # shellcheck disable=SC2086 # seen is a list of words
  fixed=" $(off "$f" "$head" "$different" $seen) "
  if [ -z "$out_line" ]; then
    addressed="$addressed $fixed" seen="" got=""
    for l in $lines; do id="$(one "$f" "$head" "$l")" seen="$seen $id@$l" got="$got $l:$id"; done
    printf '%s' "${got# }"; return 0
  fi
  # The ids that stay, then one call per finding that lost its id, until its answer is no different problem either.
  kept=""
  for w in $seen; do case "$fixed" in *" ${w%@*} "*) ;; *) kept="$kept $w" ;; esac; done
  got="" seen="$kept"
  for l in $lines; do
    id=""
    for w in $kept; do if [ "${w##*@}" = "$l" ]; then id="${w%@*}"; fi; done
    if [ -z "$id" ]; then
      while :; do
        eval "$out_line"
        id="$(one "$f" "$head" "$l")" again="$(off "$f" "$head" "$different" "$id@$l")"
        [ -n "$again" ] || break
        case "$fixed" in *" $again "*) id="loop:$id"; break ;; esac # a saved id came back after it was taken out
        fixed="$fixed$again "
      done
      seen="$seen $id@$l"
    fi
    got="$got $l:$id"
  done
  printf '%s' "${got# }"
}
# off FILE HEAD " DIFFERENT " ID@LINE...: the ids near-pairs.sh prints that are in DIFFERENT.
off() {
  local f="$1" head="$2" different="$3" id got=""
  shift 3
  for id in $(cd "$k" && bash "$HERE/near-pairs.sh" "$f" "$head" "$p" "$@" | jq -r .id); do
    case "$different" in *" $id "*) got="$got $id" ;; esac
  done
  printf '%s' "${got# }"
}
# near FILE HEAD ID@LINE...: near-pairs.sh as "ID SAVED_LINE>LINE ...", or its exit code.
near() {
  local f="$1" head="$2" out
  shift 2
  if out="$(cd "$k" && bash "$HERE/near-pairs.sh" "$f" "$head" "$p" "$@" 2>/dev/null)"; then
    printf '%s' "$out" | jq -r '"\(.id) \(.saved_line)>\(.line)"' | tr '\n' ' ' | sed 's/ $//'
  else printf 'exit=%s' "$?"; fi
}
hand "$T/open.json" '{}' && hand "$T/stale.json" '{"stale":true}'
hand "$T/stale28.json" '{"stale":true}' '[{"id":"s28","line":28}]'
want "Step 7 list, a stale entry" "$(jq -r --arg p "$p" "$q" "$T/stale.json" | tr '\n' ' ')" "s23 "
want "Step 7 list, a file with no stale field" "$(jq -r --arg p "$p" "$q" "$T/open.json")" ""
want "stale s23 at 25, new finding at 26" "$(step7 "$T/stale.json" "$K2" "22 26 42")" "22:s20 26:a-b-x 42:s40"
want "stale s23 at 25, new finding at 24, other call order" "$(step7 "$T/stale.json" "$K2" "42 24 22")" "42:s40 24:a-b-x 22:s20"
want "stale s23 at 25 and open s28 at 28, finding at 26 takes the open one" "$(step7 "$T/stale28.json" "$K2" "22 26")" "22:s20 26:s28"
want "stale s23 flagged on its line 25 keeps its id" "$(step7 "$T/stale.json" "$K2" "22 25")" "22:s20 25:s23"
want "stale s23 flagged on its moved line 26 keeps its id" "$(step7 "$T/stale.json" "$K3" "23 26")" "23:s20 26:s23"
want "stale s23 moved to 26, new finding at 27" "$(step7 "$T/stale.json" "$K3" "23 27")" "23:s20 27:a-b-x"

# The first run after the hand fix: no flag yet. finding-id.sh can't tell, so near-pairs.sh prints each open entry whose id
# went to a finding off its moved line, with the saved text. The orchestrator reads both texts.
want "no flag, new finding at 26 gets s23" "$(step7 "$T/open.json" "$K2" "22 26 42")" "22:s20 26:s23 42:s40"
want "near pairs, s23 went to 26" "$(near "$T/open.json" "$K2" s20@22 s23@26 s40@42)" "s23 25>26"
want "a different problem: s23 is taken out" "$(step7 "$T/open.json" "$K2" "22 26 42" s23)" "22:s20 26:a-b-x 42:s40"
# The finding at 24 is s20's problem, 2 lines down, and 26 is a new one. Only s23 is taken out, so s20 keeps its id.
want "two near pairs" "$(step7 "$T/open.json" "$K2" "24 26") $(near "$T/open.json" "$K2" s20@24 s23@26)" "24:s20 26:s23 s20 22>24 s23 25>26"
want "the same problem keeps s20, the different one loses s23" "$(step7 "$T/open.json" "$K2" "24 26" s23)" "24:s20 26:a-b-x"
want "near pairs print the saved text, one JSON line" \
  "$(cd "$k" && bash "$HERE/near-pairs.sh" "$T/open.json" "$K2" "$p" s23@26 2>/dev/null || true)" \
  '{"id":"s23","saved_line":25,"line":26,"summary":"sum s23","body":"body\tof s23\nline 2"}'
# The line is the moved one: at K3 s23 sits at 26.
want "near pairs, s23 on its moved line" "$(near "$T/open.json" "$K3" s20@23 s23@26)" ""
want "near pairs, s23 1 line off its moved line" "$(near "$T/open.json" "$K3" s20@23 s23@25)" "s23 26>25"
# K4 rewrote line 25, so s23 has no line at K4. A finding with its id is off it, whatever the line.
want "near pairs, s23's line was rewritten" "$(near "$T/open.json" "$K4" s23@25)" "s23 null>25"
# These pair on the exact line only, or never: no text to compare. A new id is not in the file.
want "near pairs, a stale entry" "$(near "$T/stale.json" "$K2" s23@26)" ""
hand "$T/closed.json" '{"addressed":true}'
want "near pairs, an addressed entry" "$(near "$T/closed.json" "$K2" s23@26)" ""
want "near pairs, a new id" "$(near "$T/open.json" "$K2" a-b-x@26)" ""
hand "$T/gone.json" '{"line":null,"line_gone":true}' '[{"id":"z9","line":30,"path":"b.sh"}]'
want "near pairs, an entry whose line is gone" "$(near "$T/gone.json" "$K2" s23@26)" ""
want "near pairs, an id of another path" "$(near "$T/gone.json" "$K2" z9@31)" ""
# An entry from before #5134 is matched by its text, and --addressed does not change that.
hand "$T/bare.json" '{"lens_id":null}'
want "near pairs, an entry with no lens_id" "$(near "$T/bare.json" "$K2" s23@26)" ""
# No line: a finding with a line that took such an entry is off it, and two findings with no line are not.
hand "$T/noline.json" '{"line":null}'
want "near pairs, an entry with no line and a finding at 26" "$(near "$T/noline.json" "$K2" s23@26)" "s23 null>26"
want "near pairs, an entry and a finding with no line" "$(near "$T/noline.json" "$K2" s23@)" ""
# A saved commit this clone lost: the saved line as it is.
jq '.commit_sha = "0123456789abcdef0123456789abcdef01234567"' "$T/open.json" >"$T/lost.json"
want "near pairs, a lost commit" "$(near "$T/lost.json" "$K3" s20@22 s23@26)" "s23 25>26"
# The second call is for the different finding only, and every other id stays (round 1 of #5420). The clone lost the saved
# commit, so finding-id.sh votes for the line shift, and an entry out of the vote can change the shift for the whole path.
lost() { # FILE "ID LINE" ...: a state file of open entries at a commit this clone doesn't have
  local f="$1"
  shift
  printf '%s\n' "$@" | jq -R --arg p "$p" 'split(" ") | {id: .[0], lens_id: "x", path: $p, line: (.[1] | tonumber), summary: .[0], body: "b", addressed: false}' |
    jq -s '{commit_sha: "0123456789abcdef0123456789abcdef01234567", reviewers: [{issues: .}]}' >"$f"
}
# 10 lines were added on top. s10 was fixed by hand, s18 is live at 28, and the finding at 18 is new. The whole path again
# gave 18 the posted id of s18.
lost "$T/lost18.json" "s10 10" "s18 18"
want "lost commit, first pass, findings at 18 and 28" "$(step7 "$T/lost18.json" "$K2" "18 28")" "18:s10 28:s18"
for order in "18 28" "28 18"; do
  want "lost commit, s10 is gone: live s18 keeps its id, call order $order" \
    "$(step7 "$T/lost18.json" "$K2" "$order" s10 | tr ' ' '\n' | sort | tr '\n' ' ')" "18:a-b-x 28:s18 "
done
# s10 is live at 20, s20 was fixed by hand, and the finding at 30 is new. With s20 in --addressed the answer never changed.
lost "$T/lost20.json" "s10 10" "s20 20"
want "lost commit, s20 is gone: the finding at 30 loses s20" "$(step7 "$T/lost20.json" "$K2" "20 30" s20)" "20:s10 30:a-b-x"
# Two different findings on one path in one run: two new ids, with the saved commit and without it.
want "two different findings, two new ids" "$(step7 "$T/open.json" "$K2" "21 26 42" s20 s23)" "21:a-b-x 26:a-b-x-2 42:s40"
lost "$T/lost3.json" "s10 10" "s20 20" "s35 35"
want "lost commit, two different findings, two new ids" "$(step7 "$T/lost3.json" "$K2" "20 30 45" s10 s20)" "20:a-b-x 30:a-b-x-2 45:s35"
# The next free saved id can be a different problem too: 24 gets s23, then s20, 2 lines away. near-pairs.sh prints that one
# as well, and the third call gives a new id. When 24 is s20's problem, the second answer is right.
want "the second answer is a different problem too" "$(step7 "$T/open.json" "$K2" "24 42" s20 s23)" "24:a-b-x 42:s40"
want "the second answer is the same problem" "$(step7 "$T/open.json" "$K2" "24 42" s23)" "24:s20 42:s40"
# Two lens ids that read as one problem, both findings on line 25 (round 2 of #5420). sh-x keeps its id, and test-x is a
# different problem from its saved one. The second call gives test-x the id that sh-x has, because a seen id on one line
# comes first (rule 1). `@-` can't stop that, so the same call again never ends: Step 7 merges the two and stops.
jq -n '{commit_sha: "0123456789abcdef0123456789abcdef01234567", reviewers: [{issues: [
  {id: "a-test-test-x", lens_id: "test-x", path: "a.test.sh", line: 22, addressed: false},
  {id: "a-test-sh-x", lens_id: "sh-x", path: "a.test.sh", line: 23, addressed: false}]}]}' >"$T/merge.json"
merge() { # LENS TEST-X-LINE SH-X-LINE [SEEN]: one call of Step 7 for a finding on line 25
  fid id a.test.sh "$1" --line 25 "a-test-test-x=test-x@$2" "a-test-sh-x=sh-x@$3" --addressed --seen ${4:+"$4"} \
    --run test-x@25 sh-x@25 --from "$(jq -r .commit_sha "$T/merge.json")" --to "$K2" --repo "$k"
}
want "one line, two lens ids: first pass" "$(merge test-x 22 23) $(merge sh-x 22 23 a-test-test-x@25)" "a-test-test-x a-test-sh-x"
want "one line, two lens ids: the second call gives the id in --seen" "$(merge test-x - 23 a-test-sh-x@25)" "a-test-sh-x"
want "one line, two lens ids: near-pairs.sh would print that id" "$(p=a.test.sh near "$T/merge.json" "$K2" a-test-sh-x@25)" "a-test-sh-x 23>25"
want "one line, two lens ids: taking it out changes nothing" "$(merge test-x - - a-test-sh-x@25)" "a-test-sh-x"
for args in "$T/none.json $K2 a s23@26" "$T/open.json $K2 a" "$T/open.json $K2 a s23" "$T/open.json $K2 a s23@x"; do
  rc=0
  # shellcheck disable=SC2086 # args is a list of words
  (cd "$k" && bash "$HERE/near-pairs.sh" $args >/dev/null 2>&1) || rc=$?
  want "near pairs usage, ${args#"$T/"}" "$rc" 2
done

echo "finding-id-addressed: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
