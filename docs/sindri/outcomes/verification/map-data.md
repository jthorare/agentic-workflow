# Data map for verification

A saved test run can contain several requirements. A single green run cannot tell a reviewer which changed behavior a test exercised.

## Existing producers and consumers

Baseline `46b9eed53d`. Each source anchor was checked with `git show 46b9eed53d:<path> | nl -ba`. Counts in the example are synthetic.

| Source | Current record or operation | Proposed use |
|---|---|---|
| src/Packets/Aw.Packets.Core/Kinds/Line/ProofLinks.cs:22 | Acceptance and evidence links identify the proof files. | Reference the new receipt inside the existing indexed evidence list. Preserve old payload hashes. |
| src/Packets/Aw.Packets.Core/Kinds/Line/LinePacketChecks.cs:26 | LinePacketChecks.Run applies common and kind checks. | Validate versioned references and artifact hashes. Keep runtime verification in Sindri. |
| src/Sindri/Aw.Sindri.Core/Graph/Runs/IWorkflowRunStore.cs:169 | NodeRuns returns recorded execution steps. | Use the run and node IDs for provenance. Never accept a summary as a test assertion. |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9 | The catalog binds payloads to event types and idempotency keys. | Register a private versioned event, deterministic key and generated JSON binding. Keep raw inputs out of public projections. |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18 | The card stores its identity, version and HandsOff flag. | Carry the existing card reference and expected version in the handoff. Never change its owner or pause state. |
| src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39 | Apply projects ledger events into the existing inbox. | Expose a stable subject only for a decision the owner can make. Rendering follows in PR 3. |

## Proposed VerificationReceipt contract

One receipt per project revision, requirement ID, scenario, target tip, merge base, head, harness version, attempt and probe kind. Include scope digest, fixture hash, role, production entry point, oracle revision, result, artifact digests and start/end times. The comparison references both runs. A mutation records its operator, site, mutant digest, clean control, expected failure and observed failure.

Store artifact bytes in the existing frozen proof packet. Append only a versioned reference and digest to the ledger. Packet validation owns shape and hashes. Sindri joins receipts with current requirements. No additional table or duplicate screenshots.

## Read and reconcile

Join the approved requirement set to current receipts by scope, target and scenario. Count each required scenario once. Require the same fixture and oracle for the base and head. Treat unreadable artifacts, stale heads, empty unintended fixtures and timeouts as unknown. A mutant counts as killed only if the unmodified control passes and the expected assertion fails.

Use the approved scope and exact diff from #5222. The proof reader consumes a requirement-level result. A passing probe alone cannot mark a PR ready.

## What the owner sees

A save test passes on head and fails on base. Removing its conflict guard still leaves the test green. Show “Guard removal went undetected” on that requirement and ask for one stronger test.

Use the existing Boards card and Needs You inbox from #4912. Key questions by card and decision identity. Repeated delivery updates the same question. Respect HandsOff and discard stale answers. Routine status stays on the card.

## Reversal

Disable receipt emission and keep existing proof packs readable. Missing required evidence remains unknown.
