# Count eligible outcomes and explain missing measurements

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Sindri/Aw.Sindri.Features/ListWorkflowRuns/ListWorkflowRunsService.cs:22` · `Handle` | Reuse bounded run queries for drill-down. Read every page through the frozen cutoff and mark incomplete scans unavailable. |
| `src/Sindri/Aw.Sindri.Features/GetWorkflowRun/GetWorkflowRunService.cs:73` · `Tokens` | Preserve unavailable token data. Expose measured usage separately from estimates, budgets and missing sessions. |
| `src/Sindri/Aw.Sindri.Core/Launches/ILaunchUsage.cs:13` · `OfSession` | Join by distinct session ID. Attribute retries to the same outcome, count each actual spend once and exclude test runs. |
| `src/Sindri/Aw.Sindri.Workflows/GraphTokenBudget.cs:23` · `Refuse` | Record budget exhaustion as a reason. Keep enforcement separate from reporting and never substitute a configured cap for usage. |

## Callers and effects

Use the #5222 pilot cohort and its outcome definitions. Freeze the eligibility rule, cutoff and policy version before measuring. Count each eligible PR once by immutable repository and PR identity. Tie repeated attempts and child sessions to it. Count confirmed corrections separately from comments. Include held, failed and abandoned work in the eligible population.

For each rate show numerator, denominator, exclusions, missing observations and maturity window. If 20 PRs qualify, 4 lack review and 2 of 16 reviewed PRs need correction, report 2/16 observed and 16/20 coverage. Zero eligible means unavailable. Report effort for verified outcomes alongside incomplete work. Reconcile late arrivals under a new snapshot and link the changed rows. Aggregate quietly unless a decision is needed.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Disable aggregation and keep the source records available for a clean rebuild.
