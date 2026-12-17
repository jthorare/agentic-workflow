---
aw-doc: 1
id: sindri-observability-tdd
kind: tdd
title: "Workflow observability"
status: draft
generated: write_packet.py
source-sha256: 84ca6efd4fd405e6cb9a443e7d3cbf14c7f100eb0ef831aafa8ae24aa893aa69
repos: [jthorare/agentic-workflow]
---

# Workflow observability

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

### Ph1 Define denominators and missing data for outcome metrics

### Ph2 Count eligible outcomes and explain missing measurements

### Ph3 Trace owner decisions and retries to the original case

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Count each question raised once by question version. Show reopened questions separately. Deduplicate deliveries without dropping distinct failed attempts.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Record elapsed time, retry count, tokens and cost coverage. Never turn unpriced or missing usage into zero. Show completed-only and all-intake figures side by side.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. Group by project, template revision, risk and provider. Suppress drilldowns across authorization boundaries. Use read-only aggregates. Do not auto-tune permissions or models.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | RetriesCountOnce: collapses three retries and a duplicate terminal event into one target. | Ph1 |
| TP-2 | LostOutcomes: retains unknown and pending units in the eligible denominator. | Ph1 |
| TP-3 | EmptyCohort: reports no rate and exposes the zero denominator. | Ph1 |
| TP-4 | ReplayAtCutoff: reproduces a prior result after late evidence arrives. A new watermark publishes a separate revision. | Ph1 |
| TP-5 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-6 | IntakeMembership: one abandoned intake and another with two sibling PRs yield two intakes, two PRs and only one completed intake. A shared session is charged once. | Ph1 |
| TP-7 | CutoffCrash: resume a partial cohort with repeated node attempts. Verify total effort and one visible snapshot. | Ph2 |
| TP-8 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-9 | CohortMath — verify 2/16 observed and 16/20 coverage. A zero denominator never renders as a clean result. | Ph2 |
| TP-10 | RetryCost — repeated child delivery counts one session once. A distinct retry adds cost without adding a second PR. | Ph2 |
| TP-11 | MissingUsage — missing telemetry stays unknown and configured token caps never appear as measured spend. | Ph2 |
| TP-12 | CutoffReplay — page failure suppresses the rate. Replaying a complete cutoff is stable and late data creates a traceable revision. | Ph2 |
| TP-13 | RevokedSnapshot: revoke access after warming the cache. Verify detail, counts, cost and export all exclude the revoked contribution or return unavailable. | Ph2 |
| TP-14 | ActorSpoof: a session answer and a forged owner label change no human count or adjudication. | Ph2 |
| TP-15 | WorksheetLeak: a synthetic secret in reviewer notes never reaches the worksheet or metrics.jsonl. | Ph2 |
| TP-16 | PerformanceDetailPrimary: Six decisions across ten bugs give 0.6 per bug. Four retries add no new bugs. Show the timing breakdown only on expansion. | Ph3 |
| TP-17 | PerformanceDetailBoundary: Missing samples never become a zero-duration pass. | Ph3 |
| TP-18 | PerformanceDetailInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-19 | PerformanceDetailDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-20 | PerformanceDetailRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-21 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-22 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-23 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-24 | PilotReplay: Run the proposed `Outcome=observability` fixture. Require SND-OUT-106 on its negative control and verify recovery without a second question. | Ph3 |
| TP-25 | DecisionState: Compare 8/8 with 8/10. Then remove one page and replay an empty cohort. Verify unknown and no rate differ and neither displays zero percent. | Ph3 |
| TP-26 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-27 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-28 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
