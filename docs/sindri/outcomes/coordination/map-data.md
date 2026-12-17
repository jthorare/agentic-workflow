# Data map for coordination

Two plans may target the same contract even when they edit different files. A shared path alone does not establish a conflict.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Sindri/Aw.Sindri.Core/Graph/Runs/IWorkflowRunStore.cs:24 | Admit chooses concurrency for a workflow run. | Keep run concurrency independent of semantic compatibility. Represent intentions as data, never as acquired locks. |
| src/Sindri/Aw.Sindri.Infrastructure/Ledger/Migrations/0012_retire_recipes.sql:6 | The migration drops workflow_claims. | Keep the retired table absent. Fold approved plan references by project and revision from the existing event log. |
| src/Sindri/Aw.Sindri.Infrastructure/Ledger/SqliteLedger.cs:15 | Append verifies the serving lease and idempotency inside its write transaction. | Use a stable decision key for both input orders. On retries verify the recorded payload before reusing its result. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed ProjectClaim contract

One immutable claim per project, plan revision, requirement, repository ID, target kind, semantic ID and operation. Capture the current owner, source digest, read or write semantics, compatibility interval and evidence. A plan can declare many claims. A comparison key sorts the two project IDs with their respective revisions and the shared target.

Reuse versioned plan packets for claim sets and ledger events for accepted revisions, comparisons and supersession. Build an in-memory lookup by repository and semantic target at a fixed sequence. No lease or new database. These claims describe intent and never grant permission to write.

## Read and reconcile

Join active claims by immutable repository ID and symbol, schema or API identity across projects. Compare operation and rollout windows. Mark incomplete scans unknown. Record a decision against the ordered pair of revisions. Recheck both versions and the owning card before accepting the answer. Replay of either input order must map to one decision.

Use #5222 sibling audits to identify work within each project. Cross-project comparison reads those outputs and returns one question per incompatible pair.

## What the owner sees

One project drops a field while another still reads it. Show the reader upgrade first on the owning card. Link that decision from the other project. Changing either plan retires the old answer.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable comparisons and retain historical decisions. Release stale holds only after a fresh owner check.
