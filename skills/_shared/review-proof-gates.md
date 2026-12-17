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

## Baseline

A performance baseline is a file with the numbers, the query, panel or command that gave them and the expected delta.
Line 1 names where the numbers came from:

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

`/review` does not raise a gate finding again when the review file holds it with `outcome: n/a` or `outcome: rejected`.
One exception: the diff since that close changed the path the finding names. Then the lens checks the gate on the new
code and may raise it.

Two things hold the rule:

1. The lens reads the close as a `FALSE_POSITIVE` line for that finding id and path in its recent review outcomes
   (`learnings.md`), and does not repeat it.
2. When a lens raises it anyway, `/review` keeps the old entry's `addressed`, `outcome` and reason for a finding with
   the same `id`. It reopens the finding only in an incremental review whose changed files hold the finding's `path`.
