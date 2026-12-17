---
aw-doc: 1
id: sindri-coordination-tdd
kind: tdd
title: "Cross-project coordination"
status: draft
generated: write_packet.py
source-sha256: 214fb2f427ff3368f79124ec3aed7ab843a4d80234a0e589c405349055dc1628
repos: [jthorare/agentic-workflow]
---

# Cross-project coordination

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

### Ph1 Record cross-project claims on shared behavior

### Ph2 Detect conflicting project plans before work starts

### Ph3 Resolve a conflicting sibling claim

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Key claims by project revision, repo identity and canonical symbol or API contract. Include migrations and flag lifecycle.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Serialize conflicting admissions against the latest version. Detect dependency cycles and ask for one ordering decision instead of deadlocking.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. Recompute affected consumers on merge, revert, expiry or rebase. Release only after matching compatibility evidence. Stale indexes leave uncertainty visible.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | PayloadCompatibility: replay a supported old record and reject an unknown payload version before execution. | Ph1 |
| TP-2 | DistinctOwners: separates unrelated symbols in a shared file and identical symbols in separate repositories. | Ph1 |
| TP-3 | ConflictingWindow: captures an active reader and a destructive writer across two projects. | Ph1 |
| TP-4 | OrderIndependentKey: produces one comparison for both input orders. | Ph1 |
| TP-5 | RevisedPlan: invalidates old approval. Missing owner data yields unknown. | Ph1 |
| TP-6 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-7 | ConcurrentAdmission: two first arrivals read the same empty graph. Only one commits against that sequence. Retry the other and reject a three-project cycle. | Ph1 |
| TP-8 | UnapprovedClaim: a session reports a destructive change. Assert one suggestion, no hold, and no stale release after a rebase. | Ph1 |
| TP-9 | ClaimReplay: interrupt projection rebuild and admission. No half-built index can release a hold. | Ph2 |
| TP-10 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-11 | UnrelatedNeighbors — different symbols in one file remain advisory. Identical paths in different repositories do not collide. | Ph2 |
| TP-12 | OldReader — a field drop overlaps an active consumer. Show the dependent rollout first and cite the shared schema. | Ph2 |
| TP-13 | SymmetricReplay — reversed input order and simultaneous updates yield one decision. | Ph2 |
| TP-14 | PlanMoved — a changed project invalidates the previous answer. A failed refresh cannot clear an existing conflict. | Ph2 |
| TP-15 | PartialAuthority: a reader of both projects with edit rights on only one cannot release either hold. Revoke one grant before commit and repeat. | Ph2 |
| TP-16 | ClaimConflictPrimary: Two overlapping writes expose both claims and the proposed order. | Ph3 |
| TP-17 | ClaimConflictBoundary: After a scope change an old answer leaves the newer claim unchanged. | Ph3 |
| TP-18 | ClaimConflictInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-19 | ClaimConflictDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-20 | ClaimConflictRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-21 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-22 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-23 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-24 | PilotReplay: Run the proposed `Outcome=coordination` fixture. Require SND-OUT-102 on its negative control and verify recovery without a second question. | Ph3 |
| TP-25 | DecisionState: Reverse the pair, revoke sibling access and fail a refresh. Verify one question, no leaked labels, a retained block and Wait as default. | Ph3 |
| TP-26 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-27 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-28 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
