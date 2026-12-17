# Data map for knowledge

An approved rule can outlive its source or conflict with a newer decision. Refreshing an embedding alone cannot prove the rule still applies.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Sindri/Aw.Sindri.Core/Memory/MemoryProvenance.cs:8 | MemoryProvenance links workflow, run, item and session. | Keep those references local. Add a companion revision contract with evidence hashes, scope and supersession. |
| src/Sindri/Aw.Sindri.Infrastructure/Memory/SqliteMemoryStore.cs:105 | AddOrRefresh writes fact content and metadata. DeleteExpired removes expired facts. | Require a matching live revision before serving knowledge. Treat expired text as unavailable even before cleanup. |
| src/Sindri/Aw.Sindri.Infrastructure/Ledger/Migrations/0024_proposals.sql:26 | Local sources and generalized proposal text have separate tables. | Preserve that distinction. Reference local sources by opaque IDs and route any export through the existing leak gate. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed KnowledgeRevision contract

One knowledge ID has immutable revisions. Each revision names its scope, owner role, source references and hashes, captured time, approval event, expiry and any superseded revision. Separate candidate, approved, contested and retired states. Keep source bodies out of the event payload.

Keep candidate evidence in the existing local proposal store and approved text in the scoped memory store. Record versioned approvals and tombstones in the ledger. A tombstone must survive deletion of expired fact text. Rebuild status from events. No second vector index.

## Read and reconcile

Resolve the approved revision at the captured ledger sequence, then require matching scope, unexpired source and current content hash. Exclude retired, disputed and missing revisions before ranking. Refreshing a fact cannot override retirement. Explicitly reapprove a new revision to restore it.

Use #5222 dispositions as evidence candidates. Count independent confirmations by source and behavior. A repeated comment or an unresolved thread cannot promote a rule.

## What the owner sees

A rule cites a retired API. The owner replaces it with a narrower rule. Search returns the replacement only within its intended scope. Old proof still cites the old revision without restoring it.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable learned-rule injection. Retain approvals and tombstones, and keep retired facts out of legacy results.
