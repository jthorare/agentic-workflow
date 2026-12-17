#!/usr/bin/env bash
# Tests for skills/addressReview/scripts/gate-close.sh: the rule that says whether a proof gate item may close
# (issues #5268, #5269, #5270), and the skill text that has to call it.
# Files live under one temp dir, removed on exit. No network, no git, no gh.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SKILLS="$(cd "$HERE/../.." && pwd)"
G="$HERE/gate-close.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-close.XXXXXX")"
trap 'rm -r -f -- "$T"' EXIT

fails=0 passes=0
ok() { passes=$((passes + 1)); }
bad() { echo "FAIL: $*"; fails=$((fails + 1)); }
expect() { # name, output, wanted line
  if printf '%s\n' "$2" | grep -qx -- "$3"; then ok; else bad "$1: wanted line '$3' in:"; printf '%s\n' "$2" | sed 's/^/    /'; fi
}
gate() { bash "$G" "$@" 2>&1 || true; }
has() { # name, file, fixed string
  if grep -qF -- "$3" "$2"; then ok; else bad "$1: '$3' not in ${2#"$SKILLS/"}"; fi
}
has_not() { # name, file, fixed string
  if grep -qF -- "$3" "$2"; then bad "$1: '$3' still in ${2#"$SKILLS/"}"; else ok; fi
}

E="$T/412-evidence"
mkdir -p "$E"
printf '$ rg -n nestedTx src\nsrc/db/tx.js:41: nestedTx(\n' > "$E/proof-item.md"
printf '$ sqlite3 ledger.db "EXPLAIN QUERY PLAN SELECT ..."\nSEARCH events USING INDEX ix_events_item\n' > "$E/perf-item.md"
printf 'source: production\npanel: db/ledger-read p95\np95: 12 ms\nexpected delta: -2 ms\n' > "$E/perf-item-baseline.md"
printf 'source: local\ncommand: sqlite3 ledger.db "EXPLAIN QUERY PLAN SELECT ..."\nSCAN events\nexpected: SEARCH events USING INDEX\n' > "$E/local-item-baseline.md"
cp "$E/perf-item.md" "$E/local-item.md"
cp "$E/perf-item.md" "$E/nolabel-item.md"
printf 'p95 is about 12 ms\n' > "$E/nolabel-item-baseline.md"
cp "$E/perf-item.md" "$E/memory-item.md"
printf 'source: memory\np95 was about 12 ms last month\n' > "$E/memory-item-baseline.md"
cp "$E/perf-item.md" "$E/nobase-item.md"
: > "$E/empty-item.md"

# --- guards: what today's rule already decides right ----------------------------------------------------------------
o="$(gate --gate proof --status fixed --evidence "$E/proof-item.md")"
expect "guard: fixed with an evidence file closes" "$o" "decision=close"
o="$(gate --gate proof --status fixed --evidence "$E/never-written.md")"
expect "guard: fixed with a missing evidence file stays open" "$o" "decision=open"
o="$(gate --gate sprawl --status fixed)"
expect "guard: fixed with no evidence path stays open" "$o" "decision=open"
o="$(gate --gate proof --status rejected)"
expect "guard: rejected with no reason stays open" "$o" "decision=open"
o="$(gate --gate proof --status rejected --reason "   ")"
expect "guard: rejected with a blank reason stays open" "$o" "decision=open"
o="$(gate --gate performance --status rejected --reason "will monitor after the release")"
expect "guard: rejected with a deferral stays open" "$o" "decision=open"
o="$(gate --gate performance --status n/a)"
expect "guard: n/a with no reason stays open" "$o" "decision=open"
o="$(gate --gate proof --status unresolved --reason "needs the real artifact" --evidence "$E/proof-item.md")"
expect "guard: unresolved stays open" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/perf-item.md" --baseline "$E/perf-item-baseline.md")"
expect "guard: performance fixed with evidence and a production baseline closes" "$o" "decision=close"
o="$(gate --gate performance --status fixed --evidence "$E/local-item.md" --baseline "$E/local-item-baseline.md")"
expect "guard: performance fixed with evidence and a local baseline closes" "$o" "decision=close"
rc=0; bash "$G" --gate proof --status skipped > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok; else bad "guard: an unknown status is exit 2, got $rc"; fi
rc=0; bash "$G" --gate style --status fixed > /dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok; else bad "guard: an unknown gate is exit 2, got $rc"; fi

# --- #5269: a rejection with a checkable reason closes without an evidence file ------------------------------------
o="$(gate --gate proof --status rejected --reason 'no past case: git log -S nestedTx -- src/db found no commit')"
expect "#5269: rejected with a reason and no evidence file closes" "$o" "decision=close"
expect "#5269: the close of a rejection names its outcome" "$o" "outcome=rejected"
o="$(gate --gate performance --status rejected --reason 'src/Cli/Program.cs:12 runs once per start, not per request')"
expect "#5269: a rejected performance finding closes with no baseline" "$o" "decision=close"

# --- #5270: the baseline file is never the evidence of a fix --------------------------------------------------------
o="$(gate --gate performance --status fixed --evidence "$E/perf-item-baseline.md" --baseline "$E/perf-item-baseline.md")"
expect "#5270: fixed with the baseline file as evidence stays open" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/./perf-item-baseline.md" --baseline "$E/perf-item-baseline.md")"
expect "#5270: fixed with the baseline file under another spelling stays open" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/empty-item.md" --baseline "$E/perf-item-baseline.md")"
expect "#5270: fixed with an empty evidence file stays open" "$o" "decision=open"

# --- #5268: a local baseline counts, nothing to measure closes as n/a, a baseline from memory never counts ---------
o="$(gate --gate performance --status n/a --reason 'no query, loop over IO or hot path: the diff renames a log field')"
expect "#5268: n/a with a reason closes with no baseline and no evidence" "$o" "decision=close"
expect "#5268: the close of an n/a names its outcome" "$o" "outcome=n/a"
o="$(gate --gate performance --status fixed --evidence "$E/local-item.md" --baseline "$E/local-item-baseline.md")"
expect "#5268: a local baseline is labeled local" "$o" "baseline=local"
o="$(gate --gate performance --status fixed --evidence "$E/nobase-item.md" --baseline "$E/nobase-item-baseline.md")"
expect "#5268: performance fixed with no baseline file stays open" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/nolabel-item.md" --baseline "$E/nolabel-item-baseline.md")"
expect "#5268: a baseline that names no source stays open" "$o" "decision=open"
o="$(gate --gate performance --status fixed --evidence "$E/memory-item.md" --baseline "$E/memory-item-baseline.md")"
expect "#5268: a baseline from memory stays open" "$o" "decision=open"

# --- the skill text calls the script and names the two files -------------------------------------------------------
A="$SKILLS/addressReview"
has "#5269: Step 7 calls gate-close.sh" "$A/SKILL.md" 'scripts/gate-close.sh'
has_not "#5269: Step 7 no longer keeps every item without an evidence file open" "$A/SKILL.md" 'stays open, whatever the implementer reported'
has "#5270: the orchestrator writes the baseline to <id>-baseline.md" "$A/SKILL.md" '<id>-baseline.md'
has "#5270: the implementer reads the baseline from <id>-baseline.md" "$A/implementer-prompt.md" '{evidence_dir}/<id>-baseline.md'
has_not "#5270: the implementer prompt no longer puts the baseline at <id>.md" "$A/implementer-prompt.md" 'A performance baseline is already at `{evidence_dir}/<id>.md`'
has "#5268: the gates doc says what a hot path is" "$SKILLS/_shared/review-proof-gates.md" '## Hot path'
has "#5268: the gates doc takes a local measurement as a baseline" "$SKILLS/_shared/review-proof-gates.md" 'EXPLAIN QUERY PLAN'
has "#5268: addressReview closes a gate with nothing to measure as n/a" "$A/SKILL.md" '`n/a: <reason>`'
has "#5268: the review file records the n/a outcome" "$SKILLS/_shared/review-file.md" '`fixed`, `answered`, `rejected` or `n/a`'
has "#5268: the review lens does not raise a gate closed n/a again" "$SKILLS/review/lenses/proof-and-performance.md" '`outcome: n/a`'

echo "gate-close: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
