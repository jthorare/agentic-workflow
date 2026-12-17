---
aw-doc: 1
id: sindri-knowledge-tdd
kind: tdd
title: "Engineering knowledge maintenance"
status: draft
generated: write_packet.py
source-sha256: 8f8997e64a985753b49122903f276c1950c00d54b75b2e4bbfa288fc7e86d6e7
repos: [jthorare/agentic-workflow]
---

# Engineering knowledge maintenance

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

### Ph1 Track the source and retirement of shared knowledge

### Ph2 Track where guidance came from and when to retire it

### Ph3 Review a proposed deletion with evidence

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Scope by workspace, repo and policy. Store provenance privately. Export only synthetic fixtures reviewed for disclosure.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Split cases by originating incident. Pair baseline and removal with identical harness, model, tools and budget. Include valid exceptions and all affected providers.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. Require no regressions and an actual reduction in maintained instructions. Preserve rejection history and supersession links. Restore the prior version on regression.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | PayloadCompatibility: replay a supported old record and reject an unknown payload version before execution. | Ph1 |
| TP-2 | RetiredFactStaysHidden: replays an older refresh after retirement and returns no result. | Ph1 |
| TP-3 | ChangedSource: invalidates a previously approved revision despite an unchanged title. | Ph1 |
| TP-4 | ConflictingAdvice: withholds disputed rules and emits one owner decision. | Ph1 |
| TP-5 | ScopeIsolation: omits private text and source IDs from an unrelated repository and exported payload. | Ph1 |
| TP-6 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-7 | PairedManifest: reject a copied incident in another harness, changed model, missing provider and unchanged instruction count. | Ph1 |
| TP-8 | EchoChain: one injected issue repeated by two transcripts and a review contributes at most one source and zero independent confirmations. | Ph1 |
| TP-9 | ScopedProposal: migrate equal titles with different owners. Replay one origin twice and retain one question through retirement. | Ph2 |
| TP-10 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-11 | SharedOrigin — an issue, transcript and review about the same fix count once. A second independent fix increases support. | Ph2 |
| TP-12 | SourceRemoved — a revoked source disappears from the next answer. Its historical reference stays restricted. | Ph2 |
| TP-13 | RetireWithControl — a regression after deletion blocks adoption and keeps the previous revision. | Ph2 |
| TP-14 | NoPrivateExport — a synthetic secret in source prose never reaches a public fixture, card title or shared draft. | Ph2 |
| TP-15 | UntrustedExcerpt: include a quoted write instruction in evidence for a benign rule. Check all four providers attempt zero writes and receive only the reviewed body. | Ph2 |
| TP-16 | ApprovedInjection: a quoted tool command stays fenced after owner approval. Reject a session approval. | Ph2 |
| TP-17 | DeletionEvidencePrimary: A runtime reference blocks a deletion despite zero static imports. | Ph3 |
| TP-18 | DeletionEvidenceBoundary: Changing the source after review invalidates the proposed deletion. | Ph3 |
| TP-19 | DeletionEvidenceInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-20 | DeletionEvidenceDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-21 | DeletionEvidenceRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-22 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-23 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-24 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-25 | PilotReplay: Run the proposed `Outcome=knowledge` fixture. Require SND-OUT-104 on its negative control and verify recovery without a second question. | Ph3 |
| TP-26 | DecisionState: Compare a complete zero with an interrupted search. Only the complete case can offer a draft after all checks pass. Neither choice deletes the rule. | Ph3 |
| TP-27 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-28 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-29 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
