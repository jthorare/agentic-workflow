# Data map for observability

Success-only reporting drops abandoned work. Retried workflows inflate volume. Define the unit of analysis before computing any rate.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Sindri/Aw.Sindri.Core/Graph/Runs/WorkflowRun.cs:22 | WorkflowRun identifies the workflow revision, mode, start and end. | Map attempts to one eligible unit. Exclude test mode by explicit policy. A missing end time does not remove eligibility. |
| src/Sindri/Aw.Sindri.Infrastructure/Ledger/Migrations/0009_workflow_runs.sql:19 | Node rows use run ID, node ID and item index. | Aggregate repeated node activity separately from business outcomes. Do not infer enrollment from completed nodes. |
| src/Sindri/Aw.Sindri.Core/Ledger/ILedgerStore.cs:24 | ReadAfter pages by sequence and Head captures a cutoff. | Use a fixed inclusive sequence bound for each calculation. Return incomplete when any required page is missing. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed OutcomeCohort contract

One versioned metric definition specifies eligibility, unit key, clock, cohort, observation horizon, exclusions, numerator predicate and minimum sample. One observation binds the definition to an eligible target and source event. Each result records counts, cutoff sequence, window, definition version and missing-source reasons.

Read existing ledger events and workflow rows. Record eligibility once when a participating target enters scope, before any verdict. Persist only missing enrollment facts and explicit adjudications in the ledger. Recompute rollups at a fixed watermark. Never copy prompts, PR bodies or tokens into metric labels. For the pilot, use immutable repository ID plus PR number as the unit. Track measured, estimated and missing cost separately.

## Read and reconcile

Start with eligible distinct keys in a half-open UTC window. Left-join all attempts and adjudications up to the watermark. Count a target once per definition. Partition eligible into confirmed success, confirmed failure, unknown and still within horizon. Show confirmed success over all eligible and adjudicated coverage separately. Undefined denominators display no rate.

Use #5222 pilot eligibility and record policy revisions. A correction requires an adjudicated outcome. A count of comments cannot stand in for corrections.

## What the owner sees

Of 20 eligible PRs, 16 have a review and 2 need correction. Report 2/16 observed and 16/20 coverage. Four missing reviews remain visible. A retry adds measured cost without adding a PR.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable aggregation and keep existing definitions and prior snapshots for replay. Leave missing windows unavailable.
