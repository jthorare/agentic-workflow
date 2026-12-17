# Review proof gates (shared)

Four questions a PR answers with evidence before anyone calls it merge-ready. `/review` checks them
(`skills/review/lenses/proof-and-performance.md`, `skills/review/lenses/duplication-and-simplification.md`).
`/addressReview` gathers the evidence for the ones it finds open. This is the one copy of the rules.
Referenced via: SHARED_DIR pattern (CD2).

Evidence is a command that ran and what it printed, a file path, or a query and its numbers. A claim in the PR body is
not evidence until the reviewer can open the artifact it names. Tests passing proves the tests, not the gate.

| Gate | Question | Evidence | Severity when missing |
|------|----------|----------|-----------------------|
| Proof | Does it work on real artifacts? | A detector, linter or rule: a run over the real historical bad code it targets, plus negative controls (good code it must not flag). Behaviour: the changed path run once, with its output. A made-up fixture does not count | `issue`; `blocking` for a detector or rule that never saw the real bad case |
| Regression | What changed against the old behaviour? | One row per changed path: old result, new result, each difference named and judged intended or not. Taken by running both versions, not by reading the diff | `issue`; `blocking` when an unintended difference shows |
| Sprawl | Does the repo already have this? | For each new function, module or constant block: the search run (`rg` pattern or symbol lookup) and what it found. A copy of a sibling's logic, or a hand-rolled version of an exported helper, names both `file:line` | `blocking` when an existing shared helper does the job; `issue` for a copy of sibling code that already disagrees with it |
| Performance | Is it slower than today? | A change to a query, a transaction boundary, a loop over DB calls, a cron or a hot path (see Hot path): a baseline and the expected delta. The baseline is read from the repo's observability (latency, transaction duration, query plan, row counts; read-only). A repo with no production metrics takes a local measurement, labeled `source: local` (see Baseline) | `blocking` when there is something to measure and the baseline is missing; `blocking` when the delta is a regression |

## Rules

1. Never pass a gate on opinion. "Looks equivalent" and "should be fast" are findings, not answers.
2. A gate that does not apply (no query, no new helper, docs only) says so in one line with the reason, as
   `n/a: <reason>`. It is not skipped in silence. `n/a` means nothing to measure or the gate does not apply. It never
   means "no access": where a local DB or a timed run is possible, measure.
3. Run the real artifact read-only. A backtest or baseline never writes to production data or posts to a live system.
4. Severity follows the table, then the skill's own proof bar: a finding names the missing artifact or the observed
   difference, not a worry.
5. The evidence path goes in the PR body or the reply to the finding, so the next reader can open it.

## Problem slugs

A gate finding carries `gate: proof | regression | sprawl | performance` in the review file. Nothing else makes a
finding a gate finding: not its lens alone, and never a word in its title.

A gate finding says something is absent, and a reviewer words that differently on each run. So the problem part of
its `id` comes from this list, word for word. `skills/review/scripts/gate-slug.sh` holds the same list and refuses
any other slug.

| Gate | Slug | The finding says |
|------|------|------------------|
| Proof | `no-real-run` | No run of the rule or detector over the real bad case |
| Proof | `no-negative-controls` | No run over good code the rule must not flag |
| Proof | `no-changed-path-run` | No run of the changed path with its output |
| Regression | `no-old-new-diff` | No old result and new result for a changed path |
| Regression | `unintended-difference` | The old and the new result differ, and nothing says that is wanted |
| Sprawl | `repeats-existing-helper` | A shared helper already does the job |
| Sprawl | `copies-sibling-code` | A copy of a neighbour's logic |
| Performance | `no-baseline` | No baseline for a changed query, loop, cron or hot path |
| Performance | `slower-than-baseline` | The delta against the baseline is a regression |

A finding with a path gets the id `<file-slug>-<slug>`. A finding with no path gets the gate's prefix in front:
`proof-`, `regression-`, `sprawl-` or `perf-` (`perf-no-baseline`). Two gates never share an id, so they never share
an evidence file. A duplicate from the code index keeps the index's `dup-...` id.

When a cap on the number of findings applies, a gate finding ranks below a defect finding of the same severity.

## Baseline

A performance baseline is a file with the numbers, the query, panel or command that gave them and the expected delta.
Its source line names where the numbers came from. Put it on line 1. `gate-close.sh` reads the first line that
starts with `source:`, in any letter case and with or without a list dash, and takes the word after the colon. Text
after that word is a note: `source: local (EXPLAIN on the dev DB)`. A file with a source line and no numbers is no
baseline.

- `source: production`: read from the repo's observability, read-only.
- `source: local`: measured on the fixer's machine, for a repo with no production metrics or no access to them. For a
  query: `EXPLAIN QUERY PLAN` (SQLite) or `EXPLAIN` on a local DB, old query and new query. For other code: a timed run
  of the old and the new path on the same input.

A baseline from memory is not a baseline. The baseline file and the fix's evidence are two files:
`<id>-baseline.md` and `<id>.md`. The baseline file is never the evidence of a fix.

## Hot path

A hot path is code that runs once per request, per event, per message, per row of a loop or per tick of a cron or
timer. These are not hot paths: process start, a CLI command a person runs by hand, a one-time migration or backfill,
setup and install scripts, and tests. A finding that calls one of them a hot path is wrong, and the fixer rejects it
with the `file:line` that shows when the code runs.

## Closed gate findings

`/addressReview` closes a gate finding in one of three ways, and the review file records which as `outcome`:
`fixed` with an evidence file, `rejected` with a reason a reader can check, or `n/a` with a reason.

A `fixed` gate finding needs no commit. When the new evidence shows the code is right as it stands, the evidence closes
it: `fix_commit` is `null`, `closed_head_sha` is set, and the reply names no sha. An ordinary finding still needs one.

`/review` does not raise a closed gate finding again while its code is the same. When the code changed since the
close, the lens checks the gate on the new code and may raise it, and the finding reopens. This holds for all three
outcomes.

`skills/review/scripts/gate-reopen.sh` decides whether the code changed, the same way in every review mode. It prints
`keep` or `reopen` with a reason. The comparison starts at `closed_head_sha`: the head `/addressReview` pushed
when it closed the finding. That head holds the fix commit, so a fix never reopens its own finding. It also holds the
other fixes of that run, so a rejection does not reopen on them. When the push was rejected because somebody else pushed
first, the sha is the newest commit both sides have. So their change counts as a change after the close.

- **A finding with a path** reopens when that file differs between the close and the reviewed head.
- **A finding with no path** reopens when a source line changed anywhere in the tree. Tests and docs don't count, by the
  rule of `size-gate.sh`. The finding is about what the PR does when it runs, and the lens that raises it only runs on a
  source change. So a README-only commit can't make its evidence stale.
- **An entry with no `closed_head_sha`** (closed by an older toolkit, or by a `readonly` run) starts at its `fix_commit`
  when its outcome is `fixed`. Without one it starts at the last reviewed head. That start is older than the close, so
  the finding can reopen once. The next close writes the field.
- **A sha the clone no longer has** (a force-push or a rebase, after git's cleanup) is named in the reason. The
  comparison then starts at the next sha of that list. With none left, or when `git diff` fails, the answer is
  `reopen`: "can't compare" is never read as "unchanged". The lens still reads the evidence file before it raises the
  finding.

Two things hold the rule:

1. The lens and the verifier read this PR's closed gate findings as `CLOSED_GATE` lines in their review outcomes.
   `gate-reopen.sh --lines` writes one line per closed gate finding of `{number}.json`, so the list does not depend on
   the last 30 lines of `learnings.md`. The line holds the place of the finding at this head (`src/db.js:9`, or
   `src/db.js:9-14` for the lines that replaced it), the evidence file and `keep:` or `reopen:`. A lens raises a
   `reopen:` finding only when that evidence does not show the artifact for the code at this head. The same problem on
   another line of the file is a new finding, also on `keep:`.
2. `gate-reopen.sh --ids` matches a raised gate finding to its closed entry by path, gate and slug, so it has the closed
   `id` also when the fix edited the flagged line. On `keep` only a finding inside the lines that replaced the closed
   entry's own line gets that `id`. Any other finding, and one the script can't place (the line was deleted, or
   `line_gone`), keeps its new `id` and stays live. A repeated finding costs one more close, and a live one behind a
   closed `id` is lost. Inside those lines the script can't tell the old problem from a new one of the same slug. On
   `reopen` the line doesn't matter. When a lens raises one anyway, `/review` keeps the old entry's
   `addressed`, `outcome` and reason on `keep`. On `reopen` it sets `addressed: false`, and the old `outcome`, reason,
   reply, `evidence` and `closed_head_sha` go. `fix_commit` stays: it still names the fix when the next run only reruns
   the path.

Only gate findings follow this rule. An ordinary finding that is fixed and comes back gets a new id.
