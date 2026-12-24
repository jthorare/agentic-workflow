#!/usr/bin/env bash
# Tests for `skills/postReview/scripts/post-review.sh` hunks, build and backfill (issue 5007). The fixtures in
# fixtures/post-review/ are one PR: pr.diff (a changed file with two hunks, a new file, a deleted file), pr.json,
# state.json (the findings of two reviewers) and what GitHub answers after the review is posted.
#   hunks     one "path<TAB>first<TAB>last" line per hunk a comment can sit on; a deleted file has none.
#   build     one review: a finding on a changed line is an inline comment, a finding off every hunk, a `general` one
#             and one with no line go in the body; a re-run skips ids that are posted, addressed or in an earlier body.
#   backfill  posted_comment_id and thread_id per inline finding: by the `aw-finding` marker, else by path and line.
#             A REST `reviews/{id}/comments` answer has no line or side key, only `position: N`, so the line comes
#             from the comment's diff_hunk.
# The `evidence` subcommand and build's --evidence have their own suite, post-review-evidence.test.sh.
# Bash 3.2 compatible (the macOS runner).
set -euo pipefail

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
SCRIPT="$REPO/skills/postReview/scripts/post-review.sh"
FIX="$REPO/scripts/tests/fixtures/post-review"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/post-review-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }
# eq <want> <got> <name>
eq() { if [ "$1" = "$2" ]; then ok "$3"; else fail "$3: want '$1', got '$2'"; fi; }
# rc_of <command...>: the command's exit code, output dropped.
rc_of() { local rc=0; "$@" >/dev/null 2>&1 || rc=$?; printf '%s' "$rc"; }

SHA="aaaa1111bbbb2222cccc3333dddd4444eeee5555"
HUNKS="$TMPROOT/hunks.tsv"
PLAN="$TMPROOT/plan.json"
POST="$TMPROOT/post.json"

# build_with <state> <pr> <extra args...>: the plan in $PLAN, the payload in $POST.
build_with() {
  local state="$1" pr="$2"; shift 2
  bash "$SCRIPT" build --state "$state" --pr "$pr" --hunks "$HUNKS" --out "$POST" "$@" > "$PLAN"
}
plan() { jq -r "$1" "$PLAN"; }
post() { jq -r "$1" "$POST"; }

echo "hunks"
bash "$SCRIPT" hunks "$FIX/pr.diff" > "$HUNKS"
want="$(printf 'src/orders.sh\t10\t16\nsrc/orders.sh\t39\t39\ndocs/new.md\t1\t3')"
eq "$want" "$(cat "$HUNKS")" "a line per hunk: two hunks of a changed file (one with no count), a new file, none for a deleted file"
eq 1 "$(rc_of bash "$SCRIPT" hunks "$TMPROOT/no-such.diff")" "a missing diff file exits 1"
eq 2 "$(rc_of bash "$SCRIPT" hunks)" "hunks with no file exits 2"

echo "build: where each finding goes"
build_with "$FIX/state.json" "$FIX/pr.json" --viewer reviewer-login
eq "orders-missing-file,report-count,doc-title" "$(plan '[.inline[].id] | join(",")')" "the inline findings, blocking first"
eq "no-tests,orders-old-loop,doc-scope,pr-title" "$(plan '[.body[].id] | join(",")')" "the body findings"
eq '{"path":"src/orders.sh","line":12,"side":"RIGHT"}' "$(jq -c '.comments[0] | del(.body)' "$POST")" \
  "a finding on a changed line is a comment on that line, side RIGHT"
case "$(post '.comments[0].body')" in
  "jq exits 5 on a file with no \`orders\` key."*"<!-- aw-finding: orders-missing-file -->") ok "its body ends with the aw-finding marker" ;;
  *) fail "the inline comment body has no aw-finding marker at its end" ;;
esac
eq "not on a changed line" "$(plan '.body[] | select(.id == "orders-old-loop") | .reason')" "a finding off every hunk goes to the body"
eq 0 "$(post '[.comments[] | select(.line == 30)] | length')" "and is not an inline comment"
case "$(post .body)" in
  *'**`orders-old-loop`** (src/orders.sh:30, not on a changed line)'*"Line 30 reads the file again."*) ok "the body holds its place, reason and text" ;;
  *) fail "the body does not hold the off-hunk finding" ;;
esac
eq "general" "$(plan '.body[] | select(.id == "no-tests") | .reason')" "a general finding goes to the body"
case "$(post .body)" in
  *'**`no-tests`** (general)'*"Nothing runs load_orders."*) ok "the body holds the general finding" ;;
  *) fail "the body does not hold the general finding" ;;
esac
eq "general" "$(plan '.body[] | select(.id == "pr-title") | .reason')" "a top-level finding counts as general"
eq "no line" "$(plan '.body[] | select(.id == "doc-scope") | .reason')" "a finding with a path and no line goes to the body"
eq '{"path":"docs/new.md","position":1}' "$(jq -c '.comments[] | select(.path == "docs/new.md") | del(.body)' "$POST")" \
  "a finding with only diff_position is a comment by position"
eq "correctness,docs" "$(plan '.inline[] | select(.id == "orders-missing-file") | .lenses | join(",")')" \
  "one id from two reviewers is one finding with both lenses"
eq 3 "$(post '.comments | length')" "three comments in the one review"

echo "build: the review itself"
eq "COMMENT $SHA false 1" "$(plan '"\(.event) \(.commit_id) \(.head_moved) \(.blocking)"')" "event COMMENT at the reviewed sha, one blocking"
eq "COMMENT $SHA" "$(post '"\(.event) \(.commit_id)"')" "the payload has the same event and commit"
case "$(post .body)" in
  *"7 findings: 3 on the diff, 4 below. 1 blocking."*) ok "the body counts the findings" ;;
  *) fail "the body's count line is wrong" ;;
esac
case "$(post .body)" in
  *"<!-- aw-review sha=$SHA ids=orders-missing-file,no-tests,orders-old-loop,report-count,doc-scope,doc-title,pr-title -->") ok "the body ends with the aw-review marker and every id" ;;
  *) fail "the body does not end with the aw-review marker" ;;
esac
build_with "$FIX/state.json" "$FIX/pr.json" --viewer reviewer-login --request-changes
eq "REQUEST_CHANGES" "$(plan .event)" "--request-changes with a blocking finding asks for changes"
build_with "$FIX/state.json" "$FIX/pr.json" --viewer author-login --request-changes
eq "COMMENT true" "$(plan '"\(.event) \(.self_review)"')" "the PR's own author can only comment"
jq '.headRefOid = "ffff000011112222333344445555666677778888"' "$FIX/pr.json" > "$TMPROOT/moved.pr.json"
build_with "$FIX/state.json" "$TMPROOT/moved.pr.json"
eq "true $SHA" "$(plan '"\(.head_moved) \(.commit_id)"')" "a PR head past the reviewed sha is head_moved, posted at the reviewed sha"
build_with "$FIX/state.json" "$FIX/pr.json" --body-only
eq "0 0 7" "$(printf '%s %s %s' "$(plan '.inline | length')" "$(post '.comments | length')" "$(plan '.body | length')")" \
  "--body-only puts every finding in the body"
eq "GitHub refused the inline comments" "$(plan '.body[] | select(.id == "orders-missing-file") | .reason')" "and says why"
bash "$SCRIPT" build --state "$FIX/state.json" --pr "$FIX/pr.json" --hunks none --out "$POST" > "$PLAN"
eq "inline" "$(plan 'if any(.inline[]; .id == "orders-old-loop") then "inline" else "body" end')" "--hunks none places every finding with a line inline"

echo "build: a re-run skips what is posted"
jq '(.reviewers[].issues[] | select(.id == "orders-missing-file" and .type == "inline")) |= . + {posted_comment_id: 9001}
    | (.reviewers[0].issues[] | select(.id == "orders-old-loop")) |= . + {addressed: true}' "$FIX/state.json" > "$TMPROOT/rerun.json"
jq --arg b "## Review

<!-- aw-review sha=$SHA ids=no-tests,pr-title -->" '.reviews = [{"body": "LGTM"}, {"body": $b}]' "$FIX/pr.json" > "$TMPROOT/rerun.pr.json"
build_with "$TMPROOT/rerun.json" "$TMPROOT/rerun.pr.json"
eq "already posted" "$(plan '.skipped[] | select(.id == "orders-missing-file") | .reason')" "an id with posted_comment_id is skipped"
eq "addressed" "$(plan '.skipped[] | select(.id == "orders-old-loop") | .reason')" "an addressed id is skipped"
eq "in an earlier review body,in an earlier review body" "$(plan '[.skipped[] | select(.id == "no-tests" or .id == "pr-title") | .reason] | join(",")')" \
  "ids in an earlier review's aw-review marker are skipped"
eq "report-count,doc-title|doc-scope" "$(plan '"\([.inline[].id] | join(","))|\([.body[].id] | join(","))"')" "only the rest is posted"
eq "report-count,doc-scope,doc-title" "$(post '.body | capture("ids=(?<ids>[^ ]*) -->") | .ids')" "the new marker lists only the ids of this review"
case "$(post .body)" in *orders-missing-file*|*no-tests*) fail "a skipped id is in the new body" ;; *) ok "no skipped id is in the new body" ;; esac
eq 0 "$(plan .blocking)" "a skipped blocking finding is not counted"

# A state where every id was posted: the review has nothing left.
jq '.reviewers[].issues[] |= . + {posted_comment_id: 1}' "$FIX/state.json" > "$TMPROOT/all-posted.json"
build_with "$TMPROOT/all-posted.json" "$FIX/pr.json"
eq "0 0 7" "$(plan '"\(.inline | length) \(.body | length) \(.skipped | length)"')" "a re-run with every id posted posts nothing"

echo "build: a reopened finding goes up again (#5341)"
# Both were posted on Dec 10: one inline (it has a comment id), one in the review body. /review reopened them on Dec 12.
reviews() { # <submittedAt>...: the PR file with one review per time, each listing the same ids
  jq --arg b "<!-- aw-review sha=$SHA ids=orders-missing-file,no-tests,pr-title -->" '.reviews = [$ARGS.positional[] | {body: $b, submittedAt: .}]' \
    "$FIX/pr.json" --args "$@" > "$TMPROOT/reopened.pr.json"
}
jq '(.reviewers[].issues[] | select(.id == "orders-missing-file")) |= . + {posted_comment_id: 8001, thread_id: "OLD"}
    | (.reviewers[0].issues[] | select(.id == "orders-missing-file" or .id == "no-tests")) |= . + {reopened_at: "2026-12-12T08:00:00Z"}' \
  "$FIX/state.json" > "$TMPROOT/reopened.json"
reviews 2026-12-10T08:00:00Z
build_with "$TMPROOT/reopened.json" "$TMPROOT/reopened.pr.json"
eq "true" "$(plan 'any(.inline[]; .id == "orders-missing-file")')" "a reopened finding with an old comment is posted again"
eq "true" "$(plan 'any(.body[]; .id == "no-tests")')" "and so is one an earlier review body lists"
eq "in an earlier review body" "$(plan '.skipped[] | select(.id == "pr-title") | .reason')" "one that did not reopen is still skipped"
cp "$TMPROOT/reopened.json" "$TMPROOT/reopened.after.json"
bash "$SCRIPT" backfill --state "$TMPROOT/reopened.after.json" --plan "$PLAN" --comments "$FIX/post-comments.rest.json" --threads "$FIX/post-threads.json" > /dev/null
eq "0" "$(jq '[.reviewers[].issues[] | select(.posted_comment_id == 8001 or .thread_id == "OLD")] | length' "$TMPROOT/reopened.after.json")" "the new comment and thread replace the old ones"
reviews 2026-12-10T08:00:00Z 2026-12-12T09:00:00Z
build_with "$TMPROOT/reopened.json" "$TMPROOT/reopened.pr.json"
eq "already posted|in an earlier review body" "$(plan '[.skipped[] | select(.id == "orders-missing-file" or .id == "no-tests") | .reason] | join("|")')" "posted once after the reopen, it is skipped again"
# GitHub's clock can be behind ours: the local posted_at then says that the finding went up after the reopen.
jq '.posted_at = "2026-12-12T08:30:00Z"' "$TMPROOT/reopened.json" > "$TMPROOT/skewed.json"
reviews 2026-12-12T07:59:00Z
build_with "$TMPROOT/skewed.json" "$TMPROOT/reopened.pr.json"
eq "already posted|in an earlier review body" "$(plan '[.skipped[] | select(.id == "orders-missing-file" or .id == "no-tests") | .reason] | join("|")')" "and also when GitHub's clock is behind"
# Only the second lens's copy holds reopened_at.
jq '.reviewers[0].issues[] |= del(.reopened_at)
    | (.reviewers[1].issues[] | select(.id == "orders-missing-file")) |= . + {reopened_at: "2026-12-12T08:00:00Z"}' "$TMPROOT/reopened.json" > "$TMPROOT/second.json"
reviews 2026-12-10T08:00:00Z
build_with "$TMPROOT/second.json" "$TMPROOT/reopened.pr.json"
eq "true" "$(plan 'any(.inline[]; .id == "orders-missing-file")')" "the reopen time of a second lens's copy counts"
jq '.reviewers[].issues[] |= . + {addressed: true}' "$TMPROOT/reopened.json" > "$TMPROOT/reclosed.json"
reviews 2026-12-10T08:00:00Z
build_with "$TMPROOT/reclosed.json" "$TMPROOT/reopened.pr.json"
eq "7" "$(plan '[.skipped[] | select(.reason == "addressed")] | length')" "closed again, it is not posted"

echo "build: inputs"
eq 1 "$(rc_of bash "$SCRIPT" build --state "$TMPROOT/no-such.json" --pr "$FIX/pr.json" --hunks none --out "$POST")" "a missing state file exits 1"
eq 1 "$(rc_of bash "$SCRIPT" build --state "$FIX/state.json" --pr "$TMPROOT/no-such.json" --hunks none --out "$POST")" "a missing PR file exits 1"
eq 1 "$(rc_of bash "$SCRIPT" build --state "$FIX/state.json" --pr "$FIX/pr.json" --hunks "$TMPROOT/no-such.tsv" --out "$POST")" "a missing hunks file exits 1"
eq 2 "$(rc_of bash "$SCRIPT" build --state "$FIX/state.json" --pr "$FIX/pr.json" --hunks none)" "build with no --out exits 2"
eq 2 "$(rc_of bash "$SCRIPT" build --state "$FIX/state.json" --pr "$FIX/pr.json" --hunks none --out "$POST" --bogus)" "an unknown build flag exits 2"

# backfill_with <comments file>: a fresh copy of the state in $STATE, backfilled; the report in $REPORT.
STATE="$TMPROOT/backfill.json"
REPORT="$TMPROOT/report.json"
backfill_with() {
  cp "$FIX/state.json" "$STATE"
  bash "$SCRIPT" backfill --state "$STATE" --plan "$PLAN" --comments "$1" --threads "$FIX/post-threads.json" > "$REPORT"
}
report() { jq -r "$1" "$REPORT"; }
# issue <id> <jq field list>: those fields of every copy of the finding in $STATE, one line per copy.
issue() { jq -r --arg id "$1" ".reviewers[].issues[] | select(.id == \$id) | \"$2\"" "$STATE"; }

build_with "$FIX/state.json" "$FIX/pr.json"

echo "backfill: by the aw-finding marker"
backfill_with "$FIX/post-comments.marker.json"
eq "3 0" "$(report '"\(.matched) \(.unmatched | length)"')" "all three inline findings match, across two pages of comments"
eq "9001 PRRT_missing_file
9001 PRRT_missing_file" "$(issue orders-missing-file '\(.posted_comment_id) \(.thread_id)')" "both reviewers' copies get the comment id and the thread id"
eq "9002 PRRT_report_count" "$(issue report-count '\(.posted_comment_id) \(.thread_id)')" "a thread on the second page of threads is found"
eq "9003 null" "$(issue doc-title '\(.posted_comment_id) \(.thread_id)')" "a comment with no thread keeps the comment id"
eq "doc-title" "$(report '.no_thread | join(",")')" "and is reported as no_thread"
eq "null null" "$(issue no-tests '\(.posted_comment_id) \(.thread_id)')" "a body finding gets neither id"
eq "true" "$(jq -r '.posted' "$STATE")" "the state is marked posted"
case "$(jq -r '.posted_at' "$STATE")" in
  [0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]T[0-9][0-9]:[0-9][0-9]:[0-9][0-9]Z) ok "posted_at is a UTC time" ;;
  *) fail "posted_at is not a UTC time: $(jq -r '.posted_at' "$STATE")" ;;
esac
eq "$(jq -c '[.reviewers[].issues[] | del(.posted_comment_id, .thread_id)]' "$FIX/state.json")" \
   "$(jq -c '[.reviewers[].issues[] | del(.posted_comment_id, .thread_id)]' "$STATE")" "nothing else in a finding changes"
build_with "$STATE" "$FIX/pr.json"
eq "0" "$(plan '.inline | length')" "the next build posts no inline finding again"
build_with "$FIX/state.json" "$FIX/pr.json"

echo "backfill: by the REST shape (no line or side key, position: N), no marker"
backfill_with "$FIX/post-comments.rest.json"
eq "9001 PRRT_missing_file
9001 PRRT_missing_file" "$(issue orders-missing-file '\(.posted_comment_id) \(.thread_id)')" \
  "a line finding matches the comment whose diff_hunk ends on its line, not an earlier comment in the same file"
eq "9002 PRRT_report_count" "$(issue report-count '\(.posted_comment_id) \(.thread_id)')" \
  "a line finding matches in a hunk with no line count, whatever position says"
eq "9003 null" "$(issue doc-title '\(.posted_comment_id) \(.thread_id)')" "a diff_position finding matches by position"
eq "3 " "$(report '"\(.matched) \(.unmatched | join(","))"')" "the report counts all three"

echo "backfill: other comment shapes, no marker"
# line set (the GraphQL-fed or newer REST shape) still wins over the diff_hunk.
jq -s '[.[][] | if .id == 9001 then . + {line: 12, side: "RIGHT"} | del(.diff_hunk) elif .id == 9002 then . + {line: 39, side: "RIGHT"} | del(.diff_hunk) else . end]' \
  "$FIX/post-comments.rest.json" > "$TMPROOT/with-line.json"
backfill_with "$TMPROOT/with-line.json"
eq "9001 9002" "$(printf '%s %s' "$(issue orders-missing-file '\(.posted_comment_id)' | head -1)" "$(issue report-count '\(.posted_comment_id)')")" \
  "a comment that has line matches by path and line"
# A comment whose position moved or went null after a push: original_position holds where it was posted.
for pos in null 2; do
  jq -s --argjson pos "$pos" '[.[][] | if .id == 9003 then .position = $pos else . end]' "$FIX/post-comments.rest.json" > "$TMPROOT/outdated.json"
  backfill_with "$TMPROOT/outdated.json"
  eq "9003" "$(issue doc-title '\(.posted_comment_id)')" "a diff_position finding matches by original_position when position is $pos"
done
# Nothing to go by: no marker, no line, no diff_hunk.
jq -s '[.[][] | del(.diff_hunk)]' "$FIX/post-comments.rest.json" > "$TMPROOT/bare.json"
backfill_with "$TMPROOT/bare.json"
eq "1 orders-missing-file,report-count" "$(report '"\(.matched) \(.unmatched | join(","))"')" "a comment with no marker, line or diff_hunk stays unmatched and is named"
eq "null" "$(issue report-count '\(.posted_comment_id)')" "and its finding keeps no comment id"
printf '[]\n' > "$TMPROOT/none.json"
backfill_with "$TMPROOT/none.json"
eq "0 3 true" "$(printf '%s %s %s' "$(report .matched)" "$(report '.unmatched | length')" "$(jq -r .posted "$STATE")")" \
  "no comments: nothing matched, three unmatched, the state still marked posted"

echo "backfill: the line of one comment"
# hits <comment json> <line>: how many findings match when the one finding sits on that line of f.sh.
hits() {
  printf '%s\n' "$1" | jq '[. + {id: 1, path: "f.sh"}]' > "$TMPROOT/one.comments.json"
  jq -n --argjson l "$2" '{inline: [{key: "k", id: "k", path: "f.sh", line: $l}]}' > "$TMPROOT/one.plan.json"
  printf '{"reviewers": [{"issues": [{"id": "k"}]}]}\n' > "$TMPROOT/one.state.json"
  bash "$SCRIPT" backfill --state "$TMPROOT/one.state.json" --plan "$TMPROOT/one.plan.json" \
    --comments "$TMPROOT/one.comments.json" --threads "$FIX/post-threads.json" | jq -r .matched
}
eq "0 0" "$(hits '{"diff_hunk": "@@ -10,3 +10,2 @@\n a\n-b"}' 10) $(hits '{"diff_hunk": "@@ -10,3 +10,2 @@\n a\n-b"}' 11)" \
  "a diff_hunk that ends on a removed line (side LEFT) has no new-file line"
eq "1 0" "$(hits '{"line": 9, "original_line": 7}' 7) $(hits '{"line": 9, "original_line": 7}' 9)" \
  "original_line, the line at the reviewed sha, is read before line"
eq "1" "$(hits '{"line": null, "original_line": 91, "side": "RIGHT"}' 91)" "the pulls/N/comments shape after a push (line: null) matches by original_line"
eq "1 0" "$(hits '{"diff_hunk": "@@ -0,0 +1,100 @@\n+x\n"}' 1) $(hits '{"diff_hunk": "@@ -0,0 +1,100 @@\n+x\n"}' 2)" \
  "a diff_hunk that ends in a newline counts no extra line"
eq "1 0" "$(hits '{"diff_hunk": "@@ -5,2 +5,2 @@\n a\n-b\n+c\n\\ No newline at end of file"}' 6) $(hits '{"diff_hunk": "@@ -5,2 +5,2 @@\n a\n-b\n+c\n\\ No newline at end of file"}' 7)" \
  "a \"\\ No newline at end of file\" line is not counted"
eq "0" "$(hits '{"side": "LEFT", "original_line": 10}' 10)" "a side LEFT comment has no new-file line, even with original_line (#5079)"
eq "1" "$(hits '{"side": "RIGHT", "original_line": 10}' 10)" "a side RIGHT comment keeps its original_line"
eq "0" "$(hits '{"diff_hunk": "@@ -0,0 +1,3 @@"}' 0)" "a diff_hunk that is only its header has no line, not line 0 (#5079)"
eq "0" "$(hits '{"diff_hunk": "@@ -5,0 +5,3 @@"}' 4)" "a header-only diff_hunk at +5 has no line, not the real line 4 (hunk start minus 1)"
eq "0" "$(hits '{"diff_hunk": "@@ -5,2 +5,1 @@\n a\n-b\n\\ No newline at end of file"}' 5)" \
  "a removed line followed by \"\\ No newline at end of file\" is still a removed line"

echo "backfill: inputs"
eq 1 "$(rc_of bash "$SCRIPT" backfill --state "$STATE" --plan "$PLAN" --comments "$TMPROOT/no-such.json" --threads "$FIX/post-threads.json")" "a missing comments file exits 1"
eq 2 "$(rc_of bash "$SCRIPT" backfill --state "$STATE" --plan "$PLAN" --comments "$TMPROOT/none.json")" "backfill with no --threads exits 2"
eq 2 "$(rc_of bash "$SCRIPT" bogus)" "an unknown subcommand exits 2"
eq 2 "$(rc_of bash "$SCRIPT")" "no subcommand exits 2"
eq "#   post-review.sh hunks <pr.diff>|# Exit 0 ok, 1 bad input, 2 usage." \
  "$(bash "$SCRIPT" 2>&1 >/dev/null | sed -n '4p;$p' | paste -sd'|' - || true)" "usage prints the header through its Exit line, and no code"

echo
echo "passed: $PASS, failed: $FAIL"
[ "$FAIL" -eq 0 ]
