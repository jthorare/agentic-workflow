#!/usr/bin/env bash
# More rows for skills/addressReview/scripts/gate-close.sh, beside gate-close.test.sh: which reasons count as a
# deferral, that an answer never closes a gate item, and the edges of the evidence and baseline checks.
# A reason wrongly read as a deferral keeps the item open on every run (#5269), so the honest ones are pinned here.
# Files live under one temp dir, removed on exit. No network, no git, no gh.
# No pipefail: `printf ... | grep -q` ends grep at the first match, and printf then dies on the closed pipe now and
# then. With pipefail that turned a matching row into a FAIL about 1 run in 7 (#5286).
set -eu

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
G="$HERE/gate-close.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-close-reasons.XXXXXX")"
trap 'rm -r -f -- "$T"' EXIT

fails=0 passes=0 skips=0
ok() { passes=$((passes + 1)); }
bad() { echo "FAIL: $*"; fails=$((fails + 1)); }
expect() { # name, output, wanted line
  if grep -qx -- "$3" <<< "$2"; then ok; else bad "$1: wanted line '$3' in:"; printf '%s\n' "$2" | sed 's/^/    /'; fi
}
# Rows that need jq. A box without it counts them as skipped. With jq, jq_rows_end checks the number, so it stays right.
jq_rows() { # number of rows, what they cover: true when they can run
  want_rows=$1 rows_before=$((passes + fails))
  command -v jq > /dev/null 2>&1 && return 0
  echo "SKIP: $2, $1 rows (no jq on PATH)"; skips=$((skips + $1)); return 1
}
jq_rows_end() {
  local ran=$((passes + fails - rows_before))
  if [ "$ran" -ne "$want_rows" ]; then bad "the jq block says $want_rows rows and ran $ran: fix the number in its jq_rows call"; fi
}
gate() { bash "$G" "$@" 2>&1 || true; }
closes() { # status, reason
  expect "$1 closes on: $2" "$(gate --gate performance --status "$1" --reason "$2")" "decision=close"
}
stays_open() { # status, reason
  expect "$1 stays open on: $2" "$(gate --gate performance --status "$1" --reason "$2")" "decision=open"
}

# --- honest reasons that hold a deferral word ----------------------------------------------------------------------
closes rejected "no follow-up needed: the query is gone (src/db/tx.js:41 deleted)"
closes rejected "No follow-up issue is needed, src/Cli/Program.cs:12 runs once per start"
closes rejected "needs no follow up: git grep -n nestedTx found no caller"
closes n/a "nothing to monitor: the diff renames a log field at src/log.js:9"
closes n/a "the monitor command at src/Cli/Monitor.cs:30 is run by hand, not a hot path"
closes rejected "the plan is the same as before the change: EXPLAIN QUERY PLAN prints SEARCH events USING INDEX for both"
closes rejected "src/watch/follow.js:12 follows up to 3 redirects, no query runs there"

# --- deferral words beside something a reader can check (#5281 review round 1) --------------------------------------
closes rejected "the follow-up PR #5179 already merged the index; EXPLAIN QUERY PLAN shows SEARCH"
closes rejected "fixed in the follow-up commit abc1234, see the diff"
closes rejected "the cron at src/cron.js:4 will monitor disk once a day, it is not this path"
closes rejected "scripts/heavy:12 will watch the file descriptor; no query"
closes rejected "Same as before: EXPLAIN QUERY PLAN prints SEARCH for both old and new"
closes n/a "same as before the diff: src/x.js:3 is a rename only"
closes rejected "there is no need for a follow-up: git log -S foo found no commit"
closes rejected "the reviewer asked for a follow-up; none is needed, src/a.js:3 runs at start"

# The exact forms the printed reason asks for: path/file.ext:LINE, a sha, the command in backticks (round 2).
closes rejected 'same as before: `dotnet test --filter-class LedgerTests` passes 12 of 12 on old and new'
closes rejected "the follow-up PR already landed: src/Cli/Program.cs:12 runs once per start"
closes rejected 'the follow-up PR merged it: `explain analyze select 1` on the dev db shows Index Scan'
stays_open rejected "we will monitor it"
stays_open rejected "in a follow-up PR"
stays_open rejected 'in a follow-up PR, nothing ran: ` `'
o="$(gate --gate proof --status rejected --reason "in a follow-up PR")"
expect "the printed reason names the exact forms" "$o" 'reason=the reason defers the work: name a `path/file.ext:LINE`, a sha of 7 or more hex characters, or the command in backticks'

# A file and line alone does not back a promise to watch it, and neither does a PR number or a word in hex letters.
stays_open rejected "we will monitor src/db.js:41 after the release"
stays_open rejected "Will watch src/db.js:41 in production"
stays_open rejected "tracked in the follow-up issue #5300"
stays_open rejected "the defaced page goes in a follow-up"
stays_open rejected "in a follow-up at 12:30"
stays_open rejected "I can explain this in a follow-up"

# Honest reasons that were read as a deferral (notes of #5286, #5341).
closes n/a 'src/Meta/Watch.cs:30: `we will watch for changes` via inotify, no DB call'
stays_open rejected "src/db.js:41: we will monitor it in production after the release"
closes rejected "this was a follow-up issue #5270 and it is closed: the path is gone"
closes rejected "the index was a follow-up PR that already landed last week"
# A past follow-up that nobody finished still puts the work off (#5442 review round 1).
stays_open rejected "the index was a follow-up ticket we agreed on with the team"
stays_open rejected "adding the index was a follow-up issue for next sprint"
stays_open rejected "it was a follow-up issue and it is not closed yet"
stays_open rejected "it was a follow-up issue and it isn't done yet"
stays_open rejected "it was a follow-up PR that was never merged"
stays_open rejected "it was a follow-up issue and it will be closed"
stays_open rejected "it was a follow-up PR, fine once it is merged"
stays_open rejected "it was a follow-up PR, we wait until it lands"
stays_open rejected "it was a follow-up PR that nobody has merged"
stays_open rejected "it was a follow-up issue and it is done next sprint"
stays_open rejected "it was a follow-up PR and it hasn't been merged"
stays_open rejected "it was a follow-up PR that will have been merged in May"
# A backtick typed as an apostrophe is no command, on one line or two.
stays_open rejected "$(printf 'we don`t need it now, we will monitor\nthe table won`t grow')"
closes rejected "$(printf 'same as before: `git log\n  -S nestedTx` found no commit')"
closes rejected "the follow-up PR landed as deadbeefcafe"
stays_open rejected "the follow-up PR landed as defaced"
stays_open rejected "this was moved to a follow-up issue"
o="$(gate --gate performance --status rejected --reason "we will monitor src/db.js:41")"
expect "a promise to watch a line is not asked for the line it already has" "$o" 'reason=the reason promises to watch, and a file and line do not back that: name a sha of 7 or more hex characters, or put the command or the quoted code in backticks'

# --- deferrals ------------------------------------------------------------------------------------------------------
stays_open rejected "Will monitor in production"
stays_open rejected "we'll monitor p95 after the release"
stays_open rejected "we will watch the dashboard"
stays_open rejected "to be done in a follow-up"
stays_open rejected "left for a later follow up"
stays_open rejected "tracked as a Follow-Up PR"
stays_open rejected "follow-up issue filed"
stays_open n/a "follow-up"
stays_open rejected "Same as before."
stays_open rejected "same as before, no change in behaviour"
stays_open n/a "we will monitor"

# --- an answer never closes a gate item ----------------------------------------------------------------------------
E="$T/412-evidence"
mkdir -p "$E"
printf '$ sqlite3 ledger.db "EXPLAIN QUERY PLAN SELECT ..."\nSEARCH events USING INDEX ix_events_item\n' > "$E/item.md"
printf 'Source: Local\ncommand: sqlite3 ledger.db "EXPLAIN QUERY PLAN SELECT ..."\nSCAN events\n' > "$E/item-baseline.md"
o="$(gate --gate proof --status answered --reason "the detector ran, see the PR body" --evidence "$E/item.md")"
expect "answered with an evidence file stays open" "$o" "decision=open"
o="$(gate --gate sprawl --status answered)"
expect "answered with nothing stays open" "$o" "decision=open"

# --- evidence and baseline edges -----------------------------------------------------------------------------------
o="$(gate --gate performance --status fixed --evidence "$E/item.md" --baseline "$E/item-baseline.md")"
expect "a source line in another letter case counts" "$o" "baseline=local"
expect "a closed fix names its outcome" "$o" "outcome=fixed"
o="$(gate --gate proof --status fixed --evidence "$E/item-baseline.md")"
expect "a -baseline.md evidence path stays open with no --baseline given" "$o" "decision=open"
o="$(gate --gate proof --status fixed --evidence "$E")"
expect "a directory as evidence stays open" "$o" "decision=open"
o="$(gate --gate proof --status fixed --evidence "$E/item.md")"
expect "a proof fix needs no baseline" "$o" "decision=close"
if grep -q '^baseline=' <<< "$o"; then bad "a proof fix prints no baseline line"; else ok; fi
: > "$E/empty-baseline.md"
o="$(gate --gate performance --status fixed --evidence "$E/item.md" --baseline "$E/empty-baseline.md")"
expect "an empty baseline file stays open" "$o" "decision=open"
o="$(gate --gate regression --status rejected --reason "old and new print the same 3 rows: diff out-old.txt out-new.txt is empty" --evidence "$E/never-written.md")"
expect "a rejection closes even when it names a missing evidence file" "$o" "decision=close"
rc=0; bash "$G" --gate proof > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok; else bad "a missing --status is exit 2, got $rc"; fi
rc=0; bash "$G" --gate proof --status > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok; else bad "a flag with no value is exit 2, got $rc"; fi

# --- gate-items.sh: a gate item is a finding with a `gate` field, never a keyword (#5180) --------------------------
if jq_rows 35 "gate-items.sh"; then
  cat > "$T/new.json" <<'JSON'
{"reviewers": [
  {"agent": "logic-and-invariants", "issues": [
    {"id": "parse-regression-drops-default", "summary": "Regression: parse() drops the 30s default",
     "body": "**[issue] Regression: parse() drops the 30s default** the performance of the proof is a baseline"}]},
  {"agent": "proof-and-performance", "issues": [
    {"id": "rule-no-real-run", "gate": "proof", "summary": "no run over the real bad code", "body": "x"},
    {"id": "perf-no-baseline", "gate": "performance", "summary": "no baseline", "body": "x", "addressed": true}]},
  {"agent": "duplication-and-simplification", "issues": [
    {"id": "tracker-repeats-existing-helper", "gate": "sprawl", "summary": "repeats createX", "body": "x"},
    {"id": "tracker-dead-branch", "summary": "dead branch after return", "body": "x"}]}
]}
JSON
  items="$(bash "$HERE/gate-items.sh" "$T/new.json")"
  tab="$(printf '\t')"
  expect "a finding with gate: proof is a gate item" "$items" "rule-no-real-run${tab}proof"
  expect "an addressed gate finding is still listed" "$items" "perf-no-baseline${tab}performance"
  expect "a sprawl finding of the duplication lens is a gate item" "$items" "tracker-repeats-existing-helper${tab}sprawl"
  if grep -q 'parse-regression-drops-default' <<< "$items"; then bad "an ordinary finding titled Regression is not a gate item"; else ok; fi
  if grep -q 'tracker-dead-branch' <<< "$items"; then bad "a duplication finding with no gate field is not a gate item"; else ok; fi
  if [ "$(printf '%s\n' "$items" | grep -c .)" = 3 ]; then ok; else bad "the new file has 3 gate items, got: $items"; fi

  # An older file has no gate field: the proof-and-performance lens's findings still count.
  cat > "$T/old.json" <<'JSON'
{"reviewers": [
  {"agent": "logic-and-invariants", "issues": [
    {"id": "parse-regression-drops-default", "summary": "Regression: parse() drops the 30s default", "body": "x"}]},
  {"agent": "proof-and-performance", "issues": [
    {"id": "rule-no-real-artifact-run", "summary": "no run of the rule over the real bad code", "body": "proof gate"},
    {"id": "ledger-query-baseline-missing", "summary": "the production baseline is missing", "body": "x"},
    {"id": "parse-old-new-diff-missing", "summary": "no old vs new result", "body": "regression gate"},
    {"id": "feed-slow-loop", "summary": "no PERFORMANCE numbers for the loop", "body": "x"},
    {"id": "tx-drops-retry", "summary": "REGRESSION: the retry is gone", "body": "x"},
    {"id": "feed-regression-slow", "summary": "a regression in the performance of the feed", "body": "x"},
    {"id": "matcher-no-run", "summary": "no run over the real input", "body": "Found by lens proof-and-performance."}]}
]}
JSON
  items="$(bash "$HERE/gate-items.sh" "$T/old.json")"
  # Each row holds one word the gate is read from (#5302): performance alone, upper case, and two words at once.
  expect "old file: the word performance alone, in upper case" "$items" "feed-slow-loop${tab}performance"
  expect "old file: an upper-case regression" "$items" "tx-drops-retry${tab}regression"
  expect "old file: performance goes before regression" "$items" "feed-regression-slow${tab}performance"
  expect "old file: the lens's own name is no gate word" "$items" "matcher-no-run${tab}proof"
  expect "old file: a proof-and-performance finding is a gate item" "$items" "rule-no-real-artifact-run${tab}proof"
  expect "old file: a baseline finding is a performance item" "$items" "ledger-query-baseline-missing${tab}performance"
  expect "old file: a regression gate finding is a regression item" "$items" "parse-old-new-diff-missing${tab}regression"
  if grep -q 'parse-regression-drops-default' <<< "$items"; then bad "old file: another lens's finding titled Regression is not a gate item"; else ok; fi
  # An older file, reviewed again: /review carried the old findings under `earlier-runs`, so the lens name is gone, and
  # a code-index duplicate sits under the duplication lens (#5296 review round 1). Neither has a gate field.
  cat > "$T/carried.json" <<'JSON'
{"reviewers": [
  {"agent": "logic-and-invariants", "issues": []},
  {"agent": "duplication-and-simplification", "issues": [
    {"id": "dup-parsey-matches-createy", "from_index": true, "path": "src/q.js", "line": 9, "summary": "repeats createY", "body": "x"},
    {"id": "tracker-dead-branch", "summary": "dead branch after return", "body": "x"}]},
  {"agent": "earlier-runs", "issues": [
    {"id": "ledger-query-baseline-missing", "path": "src/ledger.cs", "line": 40, "summary": "the production baseline is missing",
     "body": "**[issue] performance gate: no baseline for the changed query**", "addressed": false, "posted_comment_id": 9001},
    {"id": "dup-parsex-matches-createx", "from_index": true, "path": "src/p.js", "line": 3, "summary": "repeats createX",
     "body": "repeats the performance gate helper `createX` at shared/x.js:12", "addressed": false, "posted_comment_id": 9002},
    {"id": "parse-old-new-diff-missing", "summary": "no old vs new result", "body": "regression gate"},
    {"id": "rule-no-real-artifact-run", "summary": "no run of the rule over the real bad code", "body": "proof gate"},
    {"id": "cache-null-key", "path": "src/cache.cs", "line": 7, "summary": "a null key throws in Get", "body": "**[issue] a null key throws in Get**"},
    {"id": "parse-regression-drops-default", "summary": "Regression: parse() drops the 30s default", "body": "x"},
    {"id": "feed-bulletproof-claim", "summary": "the bulletproof parser fails on a baseline row", "body": "performance drops too"}]}
]}
JSON
  items="$(bash "$HERE/gate-items.sh" "$T/carried.json")"
  expect "old file: a from_index finding is a sprawl item under its lens" "$items" "dup-parsey-matches-createy${tab}sprawl"
  expect "old file: a carried from_index finding is a sprawl item" "$items" "dup-parsex-matches-createx${tab}sprawl"
  expect "old file: a carried performance gate finding is a performance item" "$items" "ledger-query-baseline-missing${tab}performance"
  expect "old file: a carried regression gate finding is a regression item" "$items" "parse-old-new-diff-missing${tab}regression"
  expect "old file: a carried proof gate finding is a proof item" "$items" "rule-no-real-artifact-run${tab}proof"
  if grep -q 'cache-null-key' <<< "$items"; then bad "old file: an ordinary carried finding is not a gate item, got: $items"; else ok; fi
  # A carried finding counts by the words "<gate> gate", never by one loose word (#5302).
  if grep -q 'parse-regression-drops-default\|feed-bulletproof-claim' <<< "$items"; then bad "a carried defect with a gate word in its text is not a gate item, got: $items"; else ok; fi
  if grep -q 'tracker-dead-branch' <<< "$items"; then bad "old file: a duplication finding that is not from the index is not a gate item"; else ok; fi
  if [ "$(printf '%s\n' "$items" | grep -c .)" = 5 ]; then ok; else bad "the carried file has 5 gate items, got: $items"; fi
  printf '{"reviewers": []}\n' > "$T/none.json"
  rc=0; items="$(bash "$HERE/gate-items.sh" "$T/none.json")" || rc=$?
  if [ "$rc" -eq 0 ] && [ -z "$items" ]; then ok; else bad "a file with no finding: exit $rc, printed '$items'"; fi
  printf 'not json\n' > "$T/bad.json"
  rc=0; bash "$HERE/gate-items.sh" "$T/bad.json" > /dev/null 2>&1 || rc=$?
  if [ "$rc" -eq 2 ]; then ok; else bad "a file that is not JSON: exit $rc, want 2"; fi
  # An empty file and an object with no `reviewers` list are no review file (#5302).
  : > "$T/empty.json"; printf '{}\n' > "$T/object.json"; printf '{"reviewers": {}}\n' > "$T/no-list.json"
  for f in empty object no-list; do
    rc=0; bash "$HERE/gate-items.sh" "$T/$f.json" > /dev/null 2>&1 || rc=$?
    if [ "$rc" -eq 2 ]; then ok; else bad "$f.json is not a review file: exit $rc, want 2"; fi
  done
  # A gate that is not one of the four is refused here, with the finding's id, not later by gate-close.sh (#5302).
  for g in '"style"' '"Performance"' 1; do
    printf '{"reviewers": [{"agent": "a", "issues": [{"id": "ok-item", "gate": "proof"}, {"id": "odd-item", "gate": %s}]}]}\n' "$g" > "$T/odd.json"
    rc=0; out="$(bash "$HERE/gate-items.sh" "$T/odd.json" 2>&1)" || rc=$?
    if [ "$rc" -eq 2 ] && grep -q 'odd-item' <<< "$out" && ! grep -q 'ok-item' <<< "$out"; then ok; else bad "gate $g: exit $rc, said '$out', want exit 2 with odd-item"; fi
  done
  # A GitHub-only run has no review file: SKILL.md's own two calls print nothing then, and the list when there is one (#5302).
  mkdir -p "$T/gh/reviews"
  for flag in '' '--evidence-only '; do
    line="$(grep -F "gate-items.sh\" $flag\"\$AW_DIR/reviews/{N}.json\"" "$HERE/../SKILL.md" | sed -n '1s/^ *//p')"
    rc=0; out="$(A="$HERE/.."; AW_DIR="$T/gh"; eval "$(printf '%s' "$line" | sed 's/{N}/412/g')" 2>&1)" || rc=$?
    if [ -n "$line" ] && [ "$rc" -eq 0 ] && [ -z "$out" ]; then ok; else bad "SKILL.md's gate-items.sh ${flag}call with no review file: exit $rc, said '$out'"; fi
  done
  cp "$T/new.json" "$T/gh/reviews/412.json"
  line="$(grep -F 'gate-items.sh" "$AW_DIR/reviews/{N}.json"' "$HERE/../SKILL.md" | sed -n '1s/^ *//p')"
  out="$(A="$HERE/.."; AW_DIR="$T/gh"; eval "$(printf '%s' "$line" | sed 's/{N}/412/g')" 2>&1)" || true
  expect "SKILL.md's gate-items.sh call with a review file" "$out" "rule-no-real-run${tab}proof"
  rc=0; bash "$HERE/gate-items.sh" "$T/never-written.json" > /dev/null 2>&1 || rc=$?
  if [ "$rc" -eq 2 ]; then ok; else bad "a missing file: exit $rc, want 2"; fi
  jq_rows_end
fi

# --- the prompts hand the script what it reads (#5281 review round 1) ------------------------------------------------
SKILL_MD="$HERE/../SKILL.md"
PROMPT_MD="$HERE/../implementer-prompt.md"
if grep -qF -- '--evidence "$AW_DIR/<the result' "$SKILL_MD"; then bad "Step 7 puts \$AW_DIR in front of an absolute evidence path"; else ok; fi
if grep -qF 'case "$E" in /*)' "$SKILL_MD"; then ok; else bad "Step 7 takes an absolute and a relative evidence path"; fi
if grep -qF -- '--reason "<' "$SKILL_MD"; then bad "Step 7 puts the reason in double quotes, where bash runs a command in backticks"; else ok; fi
# Run Step 7.3's own lines, read out of SKILL.md, on a result file whose reason holds a command in backticks.
# Step 7.3 reads that file with jq. The rows keep their indent, so the guard is the only change to them.
if jq_rows 3 "Step 7.3"; then
mkdir -p "$T/aw/reviews"
jq -n --arg r "same as before: \`touch $T/ran\` prints 3 rows on old and new, and it's \$HOME" \
  '{results: [{id: "other", status: "rejected", reason: "we will monitor it"}, {id: "gate-x", status: "rejected", reason: $r}]}' > "$T/aw/reviews/412-result-db.json"
printf '{"reviewers": [{"issues": [{"id": "gate-x", "fix_commit": null}]}]}\n' > "$T/aw/reviews/412.json"
{
  echo "set -eu; AW_DIR='$T/aw'"
  sed -n -e '/^   F="\$AW_DIR/p' -e '/^   [REC]="\$(jq /p' -e '/^   bash .*gate-close\.sh" --gate/,/-baseline\.md"$/p' "$SKILL_MD" |
    sed -e 's/{N}/412/g' -e 's/<module-slug>/db/' -e 's/<id>/gate-x/g' -e 's/<proof|[a-z|]*>/performance/' -e 's/<fixed|[a-z|/]*>/rejected/' \
      -e "s#\\\$A/scripts#$HERE#"
} > "$T/step7.sh"
o="$(bash "$T/step7.sh" 2>&1 || true)"
expect "Step 7.3 closes on a reason with a command in backticks" "$o" "decision=close"
if [ -e "$T/ran" ]; then bad "Step 7.3 ran the command in the reason"; else ok; fi
# Two entries with one id: the last one counts, never both reasons in one text.
jq '.results += [{id: "gate-x", status: "rejected", reason: "we will monitor it"}]' "$T/aw/reviews/412-result-db.json" > "$T/two.json"
mv "$T/two.json" "$T/aw/reviews/412-result-db.json"
expect "Step 7.3 reads the last of two entries with one id" "$(bash "$T/step7.sh" 2>&1 || true)" "decision=open"
  jq_rows_end
fi
for form in '`path/file.ext:LINE`' 'a sha of 7 or more hex characters' 'the command in backticks'; do
  if grep -qF -- "$form" "$PROMPT_MD"; then ok; else bad "the prompt names the form: $form"; fi
done
if grep -qF '`reason` is required for `rejected` and `n/a`' "$PROMPT_MD"; then ok; else bad "the prompt requires a reason for rejected and n/a"; fi

# --- rows that pin single lines of gate-close.sh (#5286: each one fails when its line is dropped) ---------------------
closes rejected "same as before: EXPLAIN shows SEARCH events USING INDEX ix_events_item on old and new"
stays_open rejected "tracked as follow-up issue #5300123"
closes rejected "we will monitor p95, and commit 1a5ba911f3 already adds the index"
closes n/a "we will watch it: \`rg -n nestedTx src\` finds no caller"
# A hard link to the baseline has another name and another spelling: only the same-file check sees it.
ln "$E/item-baseline.md" "$E/hard.md"
o="$(gate --gate performance --status fixed --evidence "$E/hard.md" --baseline "$E/item-baseline.md")"
expect "a hard link to the baseline as evidence stays open" "$o" "decision=open"
# The same path for both, with no file there and no -baseline.md name: only the string compare says why.
o="$(gate --gate performance --status fixed --evidence "$E/gone.md" --baseline "$E/gone.md")"
expect "evidence path equal to the baseline path names the baseline" "$o" "reason=the evidence path is the baseline file, not the implementer's output"
# A symlink is not the implementer's own file, with or without --baseline.
ln -s item-baseline.md "$E/link.md"
o="$(gate --gate proof --status fixed --evidence "$E/link.md")"
expect "a symlink as evidence stays open with no --baseline" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/link.md" --baseline "$E/item-baseline.md")"
expect "a symlink to the baseline as evidence stays open" "$o" "reason=the evidence path is the baseline file, not the implementer's output"
o="$(gate --gate proof --status fixed --evidence "$E/link.md")"
expect "a symlink is named as a link" "$o" "reason=the evidence path $E/link.md is a link: write the output to a file of its own"
printf '\n  \n' > "$E/newline.md"
o="$(gate --gate proof --status fixed --evidence "$E/newline.md")"
expect "an evidence file with only blank lines stays open" "$o" "decision=open"

# --- the baseline's source line (#5286) -------------------------------------------------------------------------------
base_row() { # name, wanted line, baseline text
  printf '%b' "$3" > "$E/form-baseline.md"
  expect "$1" "$(gate --gate performance --status fixed --evidence "$E/item.md" --baseline "$E/form-baseline.md")" "$2"
}
base_row "a source line with a list dash counts" "baseline=local" '- source: local\nSCAN events\n'
base_row "a source line in capitals counts" "baseline=production" 'SOURCE: production\np95: 12 ms\n'
base_row "a note after the source word counts" "baseline=local" 'source: local (EXPLAIN on the dev DB)\nSCAN events\n'
base_row "the source line may come after a title" "baseline=local" '# Baseline\n\nsource: local\nSCAN events\n'
base_row "the first source line decides" "decision=open" 'source: memory\nsource: local\nSCAN events\n'
base_row "a word that only starts with local does not count" "decision=open" 'source: locally remembered\nSCAN events\n'
base_row "a baseline with a source line and nothing else stays open" "decision=open" 'source: local\n\n'
base_row "a second source: line counts as numbers" "baseline=local" 'source: local\nsource: events, 1200 rows\n'
base_row "two source lines and nothing else stay open" "decision=open" 'source: local\nsource: local\n'
base_row "production and local and nothing else stay open" "decision=open" 'source: production\n- source: local (dev DB)\n'
base_row "a number in the note of a second source: local is no measurement" "decision=open" 'source: production\nsource: local (pg 16)\n'
base_row "a second source line with no number stays open" "decision=open" 'source: production\nsource: the Grafana panel\n'
base_row "a baseline with only blank lines is empty" "reason=the baseline file at $E/form-baseline.md is empty" '\n  \n'
base_row "production-like is not production" "decision=open" 'source: production-like staging copy\np95: 12 ms\n'
base_row "local-dev is not local" "decision=open" 'source: local-dev\nSCAN events\n'
base_row "a comma after the source word counts" "baseline=local" 'source: local, dev DB\nSCAN events\n'
# A cut UTF-8 character (`cut -c` on an EXPLAIN table) makes grep call the file binary without -a.
base_row "numbers on a line with a cut UTF-8 character count" "baseline=local" 'source: local\nSCAN events \0342\0224\n'
base_row "numbers on a line with a NUL byte count" "baseline=local" 'source: local\nSCAN \0000 events\n'
base_row "a source line with a cut UTF-8 character counts" "baseline=local" 'source: local (dev \0342\0224)\nSCAN events\n'

# --- a performance id ends in -baseline itself (#5327 review round 1) --------------------------------------------------
for id in db-no-baseline perf-slower-than-baseline; do
  printf 'SEARCH events USING INDEX ix_events_item\n' > "$E/$id.md"
  printf 'source: local\nSCAN events\n' > "$E/$id-baseline.md"
  o="$(gate --gate performance --status fixed --evidence "$E/$id.md" --baseline "$E/$id-baseline.md")"
  expect "$id closes on its own evidence file" "$o" "decision=close"
  o="$(gate --gate performance --status fixed --evidence "$E/$id-baseline.md" --baseline "$E/$id-baseline.md")"
  expect "$id stays open on its own baseline file" "$o" "decision=open"
done
o="$(gate --gate performance --status fixed --evidence "$E/perf-slower-than-baseline-baseline.md" --baseline "$E/db-no-baseline-baseline.md")"
expect "another item's baseline file stays open" "$o" "decision=open"
# The file db-no-baseline.md is the evidence of the id db-no-baseline, and the baseline of the id db-no.
o="$(gate --gate performance --status fixed --evidence "$E/db-no-baseline.md" --baseline "$E/db-no-baseline.md")"
expect "db-no-baseline.md is the baseline file of the id db-no" "$o" "reason=the evidence path is the baseline file, not the implementer's output"
printf 'source: local\nSCAN events\n' > "$E/db-baseline.md"
o="$(gate --gate performance --status fixed --evidence "$E/db-no-baseline.md" --baseline "$E/db-baseline.md")"
expect "db-no-baseline.md is no evidence for the id db" "$o" "decision=open"

# --- gate-evidence-aside.sh: an old <id>.md can't close this run's item (#5286) ---------------------------------------
AS="$HERE/gate-evidence-aside.sh"
D="$T/77-evidence"
mkdir -p "$D"
printf 'old run: SEARCH events USING INDEX\n' > "$D/perf-item.md"
printf 'source: local\nSCAN events\n' > "$D/perf-item-baseline.md"
printf 'saved evidence of a resolved item\n' > "$D/kept-item.md"
o="$(gate --gate performance --status fixed --evidence "$D/perf-item.md" --baseline "$D/perf-item-baseline.md")"
expect "before the move, the old file would close the item" "$o" "decision=close"
out="$(bash "$AS" "$D" perf-item never-had-a-file)"
expect "the move is printed" "$out" "moved $D/perf-item.md $D/perf-item.prev-1.md"
o="$(gate --gate performance --status fixed --evidence "$D/perf-item.md" --baseline "$D/perf-item-baseline.md")"
expect "after the move, fixed with nothing written stays open" "$o" "decision=open"
if [ "$(cat "$D/perf-item.prev-1.md")" = 'old run: SEARCH events USING INDEX' ]; then ok; else bad "the old evidence file keeps its text"; fi
if [ -s "$D/perf-item-baseline.md" ]; then ok; else bad "the baseline file is not moved"; fi
if [ -s "$D/kept-item.md" ]; then ok; else bad "an id that was not passed (a resolve_only item) keeps its file"; fi
if [ "$(printf '%s\n' "$out" | grep -c .)" = 1 ]; then ok; else bad "an id with no file prints nothing: $out"; fi
printf 'this run: SEARCH events USING INDEX\n' > "$D/perf-item.md"
o="$(gate --gate performance --status fixed --evidence "$D/perf-item.md" --baseline "$D/perf-item-baseline.md")"
expect "a file written after the move closes the item" "$o" "decision=close"
out="$(bash "$AS" "$D" perf-item)"
expect "a second move takes the next free number" "$out" "moved $D/perf-item.md $D/perf-item.prev-2.md"
if [ "$(cat "$D/perf-item.prev-1.md")" = 'old run: SEARCH events USING INDEX' ]; then ok; else bad "the first old file is not overwritten"; fi
rc=0; bash "$AS" "$D" > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok; else bad "gate-evidence-aside with no id is exit 2, got $rc"; fi
rc=0; bash "$AS" "$D" ../kept-item > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ] && [ -s "$D/kept-item.md" ]; then ok; else bad "an id with a slash is exit 2 and moves nothing, got $rc"; fi
rc=0; out="$(bash "$AS" "$T/no-such-dir" perf-item)" || rc=$?
if [ "$rc" -eq 0 ] && [ -z "$out" ]; then ok; else bad "a missing evidence folder is exit 0 and silent, got $rc '$out'"; fi
# SKILL.md runs the move before dispatch, and never for a resolve_only item.
has_text() { if grep -qF -- "$2" "$SKILL_MD"; then ok; else bad "SKILL.md: $1"; fi; }
has_text "Proof gate items calls gate-evidence-aside.sh" 'scripts/gate-evidence-aside.sh" "$AW_DIR/reviews/{N}-evidence"'
has_text "the move leaves resolve_only items out" 'Never pass a `resolve_only` item'

# An n/a the orchestrator wrote on an earlier run is gone before this run writes its own (#5341). Runs SKILL.md's line.
clear_line="$(sed -n 's/^ *\(rm -f -- .*result-orchestrator\.json"\).*/\1/p' "$SKILL_MD" | sed -n 1p)"
if [ -n "$clear_line" ]; then ok; else bad "SKILL.md clears an old {N}-result-orchestrator.json"; fi
mkdir -p "$T/aw/reviews"; touch "$T/aw/reviews/412-result-db.json"   # the jq block above didn't run on a box without jq
printf '{"results": []}\n' > "$T/aw/reviews/412-result-orchestrator.json"
(AW_DIR="$T/aw"; eval "$(printf '%s' "$clear_line" | sed 's/{N}/412/g')")
if [ ! -e "$T/aw/reviews/412-result-orchestrator.json" ] && [ -e "$T/aw/reviews/412-result-db.json" ]; then ok; else bad "the clear takes the orchestrator's file and no other"; fi

# --- gate-items.sh --closed: the closed gate findings of this PR, for the lenses (#5286) ------------------------------
if jq_rows 8 "gate-items.sh --closed"; then
  cat > "$T/closed.json" <<'JSON'
{"reviewers": [
  {"agent": "logic-and-invariants", "issues": [
    {"id": "parse-drops-default", "path": "src/parse.js", "addressed": true, "outcome": "fixed"}]},
  {"agent": "proof-and-performance", "issues": [
    {"id": "rule-no-real-run", "gate": "proof", "path": "src/rule.cs", "line": null, "line_gone": true, "addressed": true, "outcome": "rejected"},
    {"id": "perf-no-baseline", "gate": "performance", "path": null, "addressed": true, "outcome": "n/a"},
    {"id": "tx-no-old-new-diff", "gate": "regression", "path": "src/tx.js", "line": 12, "addressed": true, "outcome": "fixed",
     "evidence": "/e/tx-no-old-new-diff.md", "fix_commit": "aaaaaaa", "closed_head_sha": "bbbbbbb"},
    {"id": "tx-no-baseline", "gate": "performance", "path": "src/tx.js", "addressed": false}]}
]}
JSON
  items="$(bash "$HERE/gate-items.sh" --closed "$T/closed.json")"
  expect "a rejected gate finding is on the closed list" "$items" "rule-no-real-run${tab}proof${tab}rejected${tab}src/rule.cs${tab}-${tab}-${tab}-${tab}gone"
  expect "a path-less n/a gate finding is on the closed list" "$items" "perf-no-baseline${tab}performance${tab}n/a${tab}-${tab}-${tab}-${tab}-${tab}-"
  expect "a fixed gate finding is on the closed list" "$items" "tx-no-old-new-diff${tab}regression${tab}fixed${tab}src/tx.js${tab}/e/tx-no-old-new-diff.md${tab}bbbbbbb${tab}aaaaaaa${tab}12"
  if [ "$(printf '%s\n' "$items" | grep -c .)" = 3 ]; then ok; else bad "the closed list holds only addressed gate findings, got: $items"; fi
  if [ "$(bash "$HERE/gate-items.sh" "$T/closed.json" | grep -c .)" = 4 ]; then ok; else bad "without --closed every gate item is listed"; fi
  rc=0; bash "$HERE/gate-items.sh" --closed > /dev/null 2>&1 || rc=$?
  if [ "$rc" -eq 2 ]; then ok; else bad "--closed with no file is exit 2, got $rc"; fi
  # An open finding with a gate that does not exist stops the open list, not the closed one: gate-reopen.sh reads that (PR #5436 round 1).
  jq '(.reviewers[].issues[] | select((.addressed // false) == false) | .gate) |= "Performance"' "$T/closed.json" > "$T/closed-odd.json"
  if [ "$(bash "$HERE/gate-items.sh" --closed "$T/closed-odd.json" 2> /dev/null)" = "$items" ]; then ok; else bad "an open finding with an unknown gate changes the closed list"; fi
  rc=0; bash "$HERE/gate-items.sh" "$T/closed-odd.json" > /dev/null 2>&1 || rc=$?
  if [ "$rc" -eq 2 ]; then ok; else bad "an open finding with an unknown gate: the open list is exit $rc, want 2"; fi
  jq_rows_end
fi

echo "gate-close-reasons: $passes passed, $skips skipped, $fails failed"
[ "$fails" -eq 0 ]
