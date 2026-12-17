---
aw-doc: 1
id: sindri-composition-tdd
kind: tdd
title: "Workflow composition"
status: draft
generated: write_packet.py
source-sha256: 22a6495cd285457aa7ef6013a6650f59267cdbed219d33678227d284aa41e4e7
repos: [jthorare/agentic-workflow]
---

# Workflow composition

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Open decisions

See [tdd.html#questions](tdd.html#questions).

## The owner experience

See [tdd.html#experience](tdd.html#experience).

## Acceptance criteria

See [tdd.html#rules](tdd.html#rules).

## Data contract

See [tdd.html#schema](tdd.html#schema).

## Execution and recovery

See [tdd.html#service](tdd.html#service).

## Rollout and risks

See [tdd.html#risk](tdd.html#risk).

## PR order

See [tdd.html#order](tdd.html#order).

## Phases

### Ph1 Compile typed plans into existing workflow graphs

### Ph2 Check contracts when workflows call each other

### Ph3 Preview a typed workflow before activation

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Use one trigger and a directed acyclic graph. Prove every referenced output exists on every path to its consumer. Terminate unresolved branches safely.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Bind approval to graph digest, input versions, tools, policy, repo and card version. Recheck before each side effect. Plan consent cannot mint a credential.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. Reserve the full worst-case budget including retries and fan-out. Reject unbounded calls, cycles, arbitrary shell and unauthorized network access.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | PayloadCompatibility: replay a supported old record and reject an unknown payload version before execution. | Ph1 |
| TP-2 | CanonicalOrder: produces identical bytes for reordered independent steps. | Ph1 |
| TP-3 | UnsafePath: rejects a write reachable around its required approval. | Ph1 |
| TP-4 | BadBinding: reports a missing required value, incompatible type or unknown capability at the source step. | Ph1 |
| TP-5 | NoSideEffects: observes zero saves, activations and launches during both successful and failed compilation. | Ph1 |
| TP-6 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-7 | ParallelBudget: reject two concurrent six-unit calls under a ten-unit allowance. Cover nested retry overflow and replay after a committed reservation. | Ph1 |
| TP-8 | FreezeSpoof: freeze first under an owner label, then change the plan. Both attempts lack a matching consent event. | Ph1 |
| TP-9 | ActivationDrift: crash at every child boundary and activate a different revision. Rejoin only the original child. Reject stale save digests. | Ph2 |
| TP-10 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-11 | RejectBeforeStart — a missing required field starts zero child runs. Optional additive fields obey the declared version rules. | Ph2 |
| TP-12 | RetryAfterStart — simulate a crash after child creation. Replaying returns the same child for that item and a distinct child for the next item. | Ph2 |
| TP-13 | ChangedChild — activation drift and incompatible result types stop the parent without substituting another successful run. | Ph2 |
| TP-14 | CycleAndAccess — reject an indirect cycle and prove the child receives no parent push approval. | Ph2 |
| TP-15 | LiteralReference: supply a ticket string and child result containing a reference to a private output. Assert no secondary lookup and no disclosure. | Ph2 |
| TP-16 | SelfApproval: the proposing session answers an inbox question. No child starts. | Ph2 |
| TP-17 | TypedPreviewPrimary: An invalid edge identifies both endpoints and prevents activation. | Ph3 |
| TP-18 | TypedPreviewBoundary: Editing a validated revision invalidates the displayed approval. | Ph3 |
| TP-19 | TypedPreviewInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-20 | TypedPreviewDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-21 | TypedPreviewRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-22 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-23 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-24 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-25 | PilotReplay: Run the proposed `Outcome=composition` fixture. Require SND-OUT-103 on its negative control and verify recovery without a second question. | Ph3 |
| TP-26 | DecisionState: Supply text instead of DiagnosticReport v1, then change the catalog. Verify the disabled action explains the mismatch once and the old approval cannot start a run. | Ph3 |
| TP-27 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-28 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-29 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
