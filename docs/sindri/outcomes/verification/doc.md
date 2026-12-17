---
aw-doc: 1
id: sindri-verification-tdd
kind: tdd
title: "Verification engine"
status: draft
generated: write_packet.py
source-sha256: 7ba40785002ccae7d5f8f5da0b372fe216e23c852bacc016c0101c8301f024ee
repos: [jthorare/agentic-workflow]
---

# Verification engine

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

### Ph1 Bind each verification result to one requirement

### Ph2 Verify each requirement against the tested change

### Ph3 Show the inputs that changed the result

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Pin requirement, amendment, policy, environment, fixture, runner and commit digests. Never accept candidate-authored success flags.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Run role denials, both save orders, old clients against new APIs and query budgets on representative sizes when applicable.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. Report killed, survived, invalid and timed out separately. Require reviewed justification for equivalent mutants. A skipped test cannot count as proof.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | PayloadCompatibility: replay a supported old record and reject an unknown payload version before execution. | Ph1 |
| TP-2 | MatchedPair: rejects a new fixture, role or oracle between base and head. | Ph1 |
| TP-3 | MutationNeedsControl: separates a killed mutant from a surviving mutant, a broken control and a timeout. | Ph1 |
| TP-4 | ReloadViaProductionPath: rejects a helper-only success when the saved state disappears on reload. | Ph1 |
| TP-5 | LegacyProof: reads an old packet unchanged while reporting missing requirement proof. | Ph1 |
| TP-6 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-7 | InventoryCompleteness: replay failure then success with one absent caller. Preserve both gaps and hold the requirement. | Ph1 |
| TP-8 | FalseProducer: swap node IDs and try an unauthenticated owner freeze. Neither creates a record. | Ph1 |
| TP-9 | ArtifactLeak: seed synthetic secrets in text, pixels and metadata. No raw bytes or raw digest may enter the packet. | Ph1 |
| TP-10 | ReceiptCrash: interrupt each proof boundary. Reject changed inputs and verify only one matching receipt. | Ph2 |
| TP-11 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-12 | DifferentialBoundary — two callers disagree at an inclusive limit. Hold that requirement and link both observations. | Ph2 |
| TP-13 | MutationControl — flipping a predicate must fail its assertion. A compile error, timeout or surviving change cannot count as caught. | Ph2 |
| TP-14 | ChangedHead — a push between collection and save invalidates all affected receipts. An unrelated passing requirement stays visible. | Ph2 |
| TP-15 | ReplayProof — repeated delivery for identical scope and evidence updates one card and produces no duplicate question. | Ph2 |
| TP-16 | CommandSubstitution: replace the candidate test command with a stub success. Require unknown and no accepted receipt. | Ph2 |
| TP-17 | OwnerException: refuse a session and a forged decision number. Accept a current human answer exactly once. | Ph2 |
| TP-18 | HostileHead: replace the head command, attempt network access and check cleanup after timeout. | Ph2 |
| TP-19 | ProofCasePrimary: A matching pair with a surviving mutation retains the coverage warning. | Ph3 |
| TP-20 | ProofCaseBoundary: A fresh commit marks the old comparison stale. | Ph3 |
| TP-21 | ProofCaseInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-22 | ProofCaseDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-23 | ProofCaseRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-24 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-25 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-26 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-27 | PilotReplay: Run the proposed `Outcome=verification` fixture. Require SND-OUT-101 on its negative control and verify recovery without a second question. | Ph3 |
| TP-28 | DecisionState: An unreadable receipt, stale revision and timeout each show their own message. A measured mismatch shows failed. | Ph3 |
| TP-29 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-30 | ScopeBinding: Open the linked issue and compare the approved scope digest. Remove the link or amend scope and verify that old proof cannot clear the new requirement. | Ph3 |
| TP-31 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-32 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
