---
aw-doc: 1
id: sindri-production-tdd
kind: tdd
title: "Production feedback"
status: draft
generated: write_packet.py
source-sha256: f270d73ffba7b5395190f7913735c466cfc10fb8529e1e636b3a63b90b11fd15
repos: [jthorare/agentic-workflow]
---

# Production feedback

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

### Ph1 Record what actually deployed and what followed

### Ph2 Verify behavior after a release reaches its intended users

### Ph3 Trace a merged PR to its deployment outcome

### Ph4 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph5 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When Sindri evaluates a case, it shall apply this rule. Join the release digest and merge mapping to environment, cohort and observation time. Never infer rollout from a merge or an unrelated healthy service.
- **REQ-2** When Sindri evaluates a case, it shall apply this rule. Use allowlisted read-only observations. Deduplicate events, wait for the source watermark and expose missing data separately. No mutation, deploy or rollback credentials.
- **REQ-3** When Sindri evaluates a case, it shall apply this rule. On breach reopen one linked decision and attach rollback guidance. The owner may request incident investigation separately.
- **REQ-4** When Sindri evaluates a case, it shall apply this rule. Reject a stale card version or a changed input digest before committing. Refresh from the authority after an uncertain response.
- **REQ-5** When Sindri evaluates a case, it shall apply this rule. Show one question only when a person can act. Do not send a second notice on replay.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | PayloadCompatibility: replay a supported old record and reject an unknown payload version before execution. | Ph1 |
| TP-2 | GreenBuildOnly: records no deploy success when a CI check passes alone. | Ph1 |
| TP-3 | TwoArtifactsOneCommit: keeps staging and production attempts separate. | Ph1 |
| TP-4 | MissingSamples: reports unknown for zero traffic and stale provider data. | Ph1 |
| TP-5 | LateRollback: orders observations by deployment and effective time, preserves the original incident and requires new recovery proof. | Ph1 |
| TP-6 | ContractReplay: round-trip the versioned payload through the generated JSON context. Replay it twice and verify one logical result. Reject incompatible versions without publishing an action. | Ph1 |
| TP-7 | WindowRevision: share one probe between two requirements and repeat a deployment. A newer sparse-window loss reopens only the affected case and replay does not add samples. | Ph1 |
| TP-8 | ManifestReplay: discard a caller-supplied manifest and refuse a session threshold change. | Ph1 |
| TP-9 | IncidentCrash: interrupt between answer persistence and signaling. Recover once and refuse a same-host redirect or deploy route. | Ph2 |
| TP-10 | DecisionReplay: pause between read and append, then repeat a prior answer against a new revision. Verify no stale effect or duplicate signal. | Ph2 |
| TP-11 | WrongCohort — healthy staging data and old build observations cannot verify the intended production rollout. | Ph2 |
| TP-12 | SparseWindow — empty and late samples remain distinct from zero failures. Replaying the same window never doubles counts. | Ph2 |
| TP-13 | BlockedWrite — reject POST, redirect and an unapproved destination before sending traffic. | Ph2 |
| TP-14 | BreachThenRollback — repeated breaches produce one question. Rolling back marks the old outcome superseded and starts a separate observation for the restored build. | Ph2 |
| TP-15 | WrongAccount: replay matching event IDs and artifact digests under a different account. Require unknown with no verified outcome. | Ph2 |
| TP-16 | IncidentSession: reject a session answer with no event or signal. Record the matching human answer once. | Ph2 |
| TP-17 | TokenIsolation: a redirect and a second host receive zero credentials. A missing keychain entry returns unknown. | Ph2 |
| TP-18 | DeploymentOutcomePrimary: A deployment to another environment cannot complete production verification. | Ph3 |
| TP-19 | DeploymentOutcomeBoundary: A rollback preserves the failed observation and its deployment identity. | Ph3 |
| TP-20 | DeploymentOutcomeInbox: Replaying the same result leaves one card and at most one open question. An older reply cannot change a newer revision. | Ph3 |
| TP-21 | DeploymentOutcomeDesktop: Open details with the keyboard, inspect the reason at narrow width and return to the original card. Capture both states. | Ph3 |
| TP-22 | DeploymentOutcomeRollback: Disable the panel and verify that history and pending decisions remain accessible. | Ph3 |
| TP-23 | FirstOfflineVisit shows “No data yet” and Retry with no invented timestamp. A cached view shows age. The inbox distinguishes no decisions from offline sources. Reconnect refreshes before owner navigation. | Ph3 |
| TP-24 | NativeAccess uses the supported screen reader. Assert accessible names, reading order, announced changes, keyboard activation and focus return. Measure at least 4.5:1 body contrast and 3:1 focus contrast. Verify a 390 px viewport and enlarged text. | Ph3 |
| TP-25 | InspectEvidence opens the exact evidence for the visible version. Stale results never replace it with a later success. Restore focus to the originating card when the evidence closes. | Ph3 |
| TP-26 | PilotReplay: Run the proposed `Outcome=production` fixture. Require SND-OUT-105 on its negative control and verify recovery without a second question. | Ph3 |
| TP-27 | DecisionState: Exercise all four incomplete outcomes. Replay the same breach twice and confirm only one Investigate row appears above older routine requests. | Ph3 |
| TP-28 | CurrentDecision: Replay one question twice and confirm one announcement. Keep the current decision above secondary evidence while loading and preserve the last checked time. | Ph3 |
| TP-29 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph4 |
| TP-30 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph5 |
