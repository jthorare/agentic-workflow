# Lens: proof, regressions and performance

Focus: the diff says it works, but nothing shows it on real artifacts, against the old behaviour or against production load.
Runs when any non-test source changes. Rules, evidence and severity: `skills/_shared/review-proof-gates.md` (read it first).

## Look for

1. **Proof.** The diff adds a detector, linter rule, parser, matcher or migration step. Find the run over the real bad
   input it targets and the negative controls: in the PR body, the evidence paths or committed test fixtures taken from
   real cases. A rule tested only on strings written for the test has no proof. For other behaviour, find the changed
   path run once with its output.
2. **Regression.** For each changed path, name the old result and the new result on the same input. Read the removed
   lines, not only the added ones: what did the old code do that the new code drops (a default, a retry, an ordering, a
   null case)? Report each unexplained difference.
3. **Guard coverage.** The diff adds or changes a guard: a check, a limit or a permission. Find the test that calls the
   public entry point (the route, command or exported function) and would fail with the guard removed. A test that
   calls only the helper proves the helper, not the shipped path. Name the entry point and the guard's `file:line`.
4. **Performance.** The diff changes a query shape, an index use, a transaction boundary, a loop that calls the
   database, a cron or a hot path. Find the production baseline (latency, transaction duration, query plan, row counts)
   in the PR body or evidence, and the expected delta. A baseline labeled `source: local` counts for a repo with no
   production metrics (`review-proof-gates.md`, "Baseline"). Name the observability source the repo has (metrics,
   traces, `EXPLAIN` read-only) in the finding when it is missing, so the fixer knows where to look. With none, name
   the local measurement that would do. Call a path hot only when it fits "Hot path" in `review-proof-gates.md`.

## Do not flag

- A gate with nothing to measure: no query, no loop over IO, no new rule. Say "n/a: <reason>" in the summary.
- A gate finding this PR already closed, as `fixed`, `rejected` or `outcome: n/a`: it shows as a `CLOSED_GATE` line
  with its id, its place (`path:line`) and evidence file in the recent review outcomes. Raise it again only when its line says `reopen:`,
  and then under the same id (`review-proof-gates.md`, "Closed gate findings"). Read the evidence file first: raise
  the finding only when that file does not show the artifact for the code at this head. A line that says `keep:` stays
  closed, also when this diff holds the fix itself. The same problem on another line of that file is not closed: raise
  it as a new finding.
- Wording or layout of the evidence. Report only what is absent or contradicted.

## Proof

Each finding sets `gate` to `proof`, `regression` or `performance`, and takes the problem part of its `id` from that
gate's list in `review-proof-gates.md`, "Problem slugs". It names the changed `path:line` and the artifact that is missing
or the difference found. Severity per the table in `review-proof-gates.md`. Quote the PR body line you read when it
claims evidence you could not open.
