# Developer contract · DeploymentObservation

Proposed changes against `46b9eed53d`. New paths start at line 1. These additions govern the three cards.

## Landing order

Merge one PR at a time. Observability 1 defines the cohort only. Then verification 1–3, observability 2–3, coordination 1–3, composition 1–3, knowledge 1–3 and production 1–3. Rebase before touching the event catalog, run store, run response or overlapping Workflows and Reviews panels. Verification owns shared edits once. Later packets register one extension each.

## PR changes and tests

| PR | Path | Contract |
|---|---|---|
| 1 | `src/Sindri/Aw.Sindri.Core/Outcomes/DeploymentObservation.cs:1` (new) | Pin version 1. Round-trip `tests/Aw.Sindri.Tests/Golden/Outcomes/DeploymentObservation.v1.json:1` (new). Reject unknown versions. |
| 1 | `src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9` | Append this private contract in landing order. Defer observability runtime wiring to PR 2. |
| 1 | `docs/csharp/sindri.md:1` | Document schema and rollback. Review `deps.yaml:336` on new edges. No new environment keys. |
| 2 | `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OpenTelemetryProbeReader.cs:1` (new) | Produce the versioned response below. Test stale input and disabled state. |
| 2 | `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OutcomeMetricsWriter.cs:1` (new in verification) | Append the local measures below. Replay twice and compare unique keys. |
| 3 | `src/Sindri/Aw.Sindri.Ui/Views/Item/ItemSheet.axaml:59` | Open the linked result and compare each field against the captured response. Test offline return and stale answers. |

Under `tests/Aw.Sindri.Tests/Outcomes/`, create these files at line 1. Apply the listed Lane trait and `Outcome=production` to every test. Keep the pilot harness separate.

- PR 1 · `DeploymentObservationContractTests.cs` · Lane=unit · GreenBuildOnly · TwoArtifactsOneCommit · MissingSamples · LateRollback · ContractReplay · WindowRevision · ManifestReplay
- PR 2 · `DeploymentObservationServiceTests.cs` · Lane=integration · CrashAfterPage · WrongCohort · SparseWindow · BlockedWrite · BreachThenRollback · WrongAccount · IncidentSession · TokenIsolation
- PR 3 · `DeploymentObservationPanelTests.cs` · Lane=integration · DeploymentOutcomePrimary · DeploymentOutcomeBoundary · DeploymentOutcomeInbox · DeploymentOutcomeDesktop · DeploymentOutcomeRollback · FirstOfflineVisit · NativeAccess · InspectEvidence · PilotReplay · DecisionState · CurrentDecision

## Handoff and response

Verification PR 1 adds `src/Sindri/Aw.Sindri.Core/Outcomes/OutcomeLink.cs:1` with caseId, itemId, optional cardId and cardVersion, resultId, revision, decisionId, inputDigest and handsOff. PR 2 binds the stable intake case to the item and any later card. PR 3 adds one non-positional link at `src/Sindri/Aw.Sindri.Core/Boards/BoardCardView.cs:8` and one shared question factory at `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:19`. Project via `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39`. Needs You opens ItemSheet until Boards exists. Navigation never answers a question. Require the human token and current version for owner decisions.

PR 2 extends `sindri wf run-show <run> --json` with nullable `outcomes.production` containing `version,caseId,resultId,revision,state,reasonCode,deploymentId,artifactDigest,environment,cohort,sample,minimum,windowEnd,watermark,breach,rollbackId`. Missing or unsupported data displays unknown. Keep the read exit unchanged. PR 3 uses the same response through the API.

## Switch

Verification PR 1 defines `repos[].outcomes` at `docs/csharp/sindri-profile.md:35`. Each packet documents its keys and checks drift via `scripts/check-profile-doc.mjs:27`. Verification PR 2 extends `src/Sindri/Aw.Sindri.Infrastructure/Profile/ProfileKeyText.cs:20` with a named repo selector. Test one matching block-style entry and refuse missing or duplicate names without rewriting the list. In the isolated demo fixture only, after configuring required inputs, enable observation ingestion and later disable it with the second command. Default off.

```sh
sindri profile set repos.demo.outcomes.production true
sindri profile set repos.demo.outcomes.production false
```

## Dependencies and recovery

PR 1 defines a recorded GitHub Deployments adapter in `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/GitHubDeploymentReader.cs:1` and a signed deployment-event fixture at `tests/Aw.Sindri.Tests/Outcomes/Fixtures/release.v1.json:1`. Use that authenticated event as the manifest. Require schemaVersion 1, providerAccountId, repositoryId, deploymentId, attempt, environment, cohort, sourceSha, mergeSha, artifactSha256, effectiveAt, issuer and signature. Verify the signed canonical payload against a pinned fixture key. Never trust CI status alone.

PR 2 adds recorded local OpenTelemetry lost_write observations per qualifying edit in `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OpenTelemetryProbeReader.cs:1`. Register service `outcome-probes` under services. Define `repos[].outcomes.probes` in the profile and drift checker. Before enabling, the release owner sets `sindri profile set repos.demo.outcomes.probes.edit-loss-v1.minimum 30`, `sindri profile set repos.demo.outcomes.probes.edit-loss-v1.maxLosses 0` and `sindri profile set repos.demo.outcomes.probes.edit-loss-v1.hours 24`. Require all three and pin their revision using the owner-only threshold action before sampling. The settings alone grant no authority. Pause with `sindri services pause outcome-probes`. CrashAfterPage kills the fixture worker after page commit before cursor update. Restart, replay that page and compare all event IDs and counts against uninterrupted ingestion. No live credentials or outbound requests.

## Measures

PR 2 uses OutcomeMetricsWriter inside Sindri. Resolve the local state root and repo slug directly. The equivalent shell path is `$AW_DIR/roi/production/metrics.jsonl`. Deduplicate by caseDigest, revision, metric and cutoff. Append schemaVersion, cohort, riskBand, templateRevision, eligible, observed, missing, numerator, denominator, positive, invalidPositive, heldAt, resolvedAt and labelStatus. Compute unqualified closures / closures plus qualified outcomes and overdue unknowns / eligible deployments. Also report invalid positives per positive and median resolved hold minutes with pending counts. Zero denominators stay unknown.

Start with a four-week baseline. ReceiptCheck reads signed or pinned results. EventReplay independently reconstructs outcomes from ordered events. The writer joins both keyed verdicts in the local worksheet automatically. Leave conflicts unknown. Only the repository owner adjudicates ambiguous corrections using the human-token action opened from Needs You. No manual calibration labels. Inspect with `jq -c '{metric,numerator,denominator,missing,labelStatus}' "$AW_DIR/roi/production/metrics.jsonl"`. Record numbered exceptions with date, owner and reason in the packet’s `status.md` Decisions section.

## Refusals

PR 2 supplies these operation results. Exit is the status of the proposed fixture checker on unexpected refusal (0 on a match). An expected negative control passes its test. Keep `SND-OUT-105` as the fixture diagnostic and attach the domain code as structured detail. Authentication failures always return SND-AUTH-002 before domain checks. Existing read verbs and the .NET test runner keep their own exits.

| Code | Reason | HTTP | Exit |
|---|---|---|---|
| SND-DEPLOY-001 | wrong cohort | 409 | 2 |
| SND-DEPLOY-002 | blocked write | 403 | 2 |
| SND-DEPLOY-003 | confirmed breach | 409 | 2 |
| SND-DEPLOY-004 | unregistered probe | 422 | 2 |

## Independent review mapping

Claude developer experience findings in source order · 1/2/5/7/8/11 dependencies · 3 tests · 4/9 order · 6 switch · 10 measures · 12 refusals.
