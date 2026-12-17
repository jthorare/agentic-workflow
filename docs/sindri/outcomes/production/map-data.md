# Data map for production

A passing build proves neither deployment nor recovery. A deployment can cover multiple changes, and the same commit can produce several artifacts.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Forge/Aw.Forge.Core/Pulls/CheckRun.cs:9 | CheckRun describes a CI result at a SHA. | Keep CI distinct. Define a provider-neutral deployment observation with its own identity and digest. |
| src/Sindri/Aw.Sindri.Core/Connections/Polling/IPollCursors.cs:13 | Get and Save use connection and event kind. | Define a bounded cursor value for the source partitions. Advance only after all corresponding observations commit. |
| src/Sindri/Aw.Sindri.Infrastructure/Connections/Polling/SqlitePollCursors.cs:36 | Save persists progress independently. | Specify crash recovery by replaying stable event IDs. Never advance past a failed page. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed DeploymentObservation contract

One deployment identity combines provider, immutable repository ID, environment, deployment ID and attempt. Record artifact digest, source revision, rollout cohort and effective time. Each observation adds provider event ID, observed time, received time, measurement window, sample count, signal definition version and status. A rollback links to its own deployment.

Append normalized transitions and window summaries to the existing ledger. Keep raw measurements in the monitoring system. Reference evidence by digest and opaque locator. Reuse polling cursors only at their actual source granularity. No external credentials in events and no new time-series store.

## Read and reconcile

Join by provider deployment identity and artifact digest. Resolve affected cards through verified source membership. Compare the same environment, cohort and signal definition across baseline and observation windows. A partial rollout, missing attribution, stale signal or insufficient traffic remains unknown. Preserve late corrections and ignore exact redelivery.

Use #5222 merged targets as candidates for deployment attribution. Link observations to a verified release manifest. A merge does not start a health window.

## What the owner sees

A release reaches 10 percent of traffic. The service reports zero errors on zero sampled requests. Show “Waiting for traffic” and keep the rollout unverified. One recovery sample cannot close a rollback.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable observation ingestion, show when data was last complete and keep historical evidence. No action here can deploy or roll back production.
