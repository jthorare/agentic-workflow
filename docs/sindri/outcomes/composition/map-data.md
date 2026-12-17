# Data map for composition

A proposed plan must have a reproducible meaning before anyone approves it. The existing workflow runtime already knows how to execute a validated graph.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Sindri/Aw.Sindri.Core/Graph/GraphSpec.cs:15 | GraphSpec describes the runtime graph. | Lower approved plan elements into existing nodes and edges. Allow only registered block types. |
| src/Sindri/Aw.Sindri.Core/Graph/Validation/GraphValidator.cs:17 | Validate checks structure, budgets, cycles and upstream references. | Reuse graph validation and map each returned finding to a source step. Add only plan-specific type and effect checks. |
| src/Sindri/Aw.Sindri.Core/Graph/IWorkflowStore.cs:28 | Save accepts a base revision and a graph. | Define the draft handoff with the expected revision. Keep activation separate and require a matching digest. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed TypedPlan contract

One plan version contains stable step IDs, typed ports, dependency edges, required capabilities, allowed effects, cost bounds and explicit approval boundaries. Pin the approved scope digest, compiler version and block catalog digest. A successful compilation returns one GraphSpec, a canonical digest and a source map from nodes to steps. A failure returns only diagnostics. Pin each child revision, input and output schema hashes, parent run, node and item index. Reuse the recorded child ID on replay.

Store the approved source in the existing packet and the compiled draft in workflow_revision. Reference both digests from one ledger record. Keep source maps in the packet. No additional execution store or interpreter. Compilation itself has no persistence or launch capability.

## Read and reconcile

Resolve each step against the pinned block catalog. Check type compatibility, required inputs, resource bounds and approval dominance on every route to a write. Lower in deterministic dependency order with stable ID tie breaks. Run GraphValidator on the result. Recompute the digest before save. A changed scope, catalog or compiler requires fresh review.

Use the board workflows in #5222 as first callers. A child resolves its own permissions. No parent approval travels across a typed call.

## What the owner sees

A read returns an optional string. A write requires a repository ID. Reject the connecting edge at the named input before storing any revision. Show the missing conversion on the existing card.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable new compilation and keep prior validated revisions. Discard unapproved drafts through the existing workflow lifecycle. Never activate a fallback automatically.
