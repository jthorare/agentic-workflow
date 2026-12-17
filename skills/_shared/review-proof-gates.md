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
| Performance | Is it slower than production today? | A change to a query, a transaction boundary, a loop over DB calls, a cron or a hot path: a baseline read from the repo's observability (latency, transaction duration, query plan, row counts; read-only) and the expected delta | `blocking` when the baseline is missing; `blocking` when the delta is a regression |

## Rules

1. Never pass a gate on opinion. "Looks equivalent" and "should be fast" are findings, not answers.
2. A gate that does not apply (no query, no new helper, docs only) says so in one line with the reason. It is not skipped
   in silence.
3. Run the real artifact read-only. A backtest or baseline never writes to production data or posts to a live system.
4. Severity follows the table, then the skill's own proof bar: a finding names the missing artifact or the observed
   difference, not a worry.
5. The evidence path goes in the PR body or the reply to the finding, so the next reader can open it.
