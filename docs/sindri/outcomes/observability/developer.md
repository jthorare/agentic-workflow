# Developer contract · OutcomeCohort

Proposed changes against `46b9eed53d`. New paths start at line 1. These additions govern the three cards.

## Landing order

Merge one PR at a time. Observability 1 defines the cohort only. Then verification 1–3, observability 2–3, coordination 1–3, composition 1–3, knowledge 1–3 and production 1–3. Rebase before touching the event catalog, run store, run response or overlapping Workflows and Reviews panels. Verification owns shared edits once. Later packets register one extension each.

## PR changes and tests

| PR | Path | Contract |
|---|---|---|
| 1 | `src/Sindri/Aw.Sindri.Core/Outcomes/OutcomeCohort.cs:1` (new) | Pin version 1. Round-trip `tests/Aw.Sindri.Tests/Golden/Outcomes/OutcomeCohort.v1.json:1` (new). Reject unknown versions. |
| 2 | `src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9` | Use the shared registry from verification. Wire observability only in PR 2. |
| 1 | `docs/csharp/sindri.md:1` | Document schema and rollback. Review `deps.yaml:336` on new edges. No new environment keys. |
| 2 | `src/Sindri/Aw.Sindri.Features/GetWorkflowRun/GetWorkflowRunService.cs:73` | Produce the versioned response below. Test stale input and disabled state. |
| 2 | `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OutcomeMetricsWriter.cs:1` (new in verification) | Append the local measures below. Replay twice and compare unique keys. |
| 3 | `src/Sindri/Aw.Sindri.Ui/Views/Item/ItemSheet.axaml:59` | Open the linked result and compare each field against the captured response. Test offline return and stale answers. |

Under `tests/Aw.Sindri.Tests/Outcomes/`, create these files at line 1. Apply the listed Lane trait and `Outcome=observability` to every test. Keep the pilot harness separate.

- PR 1 · `OutcomeCohortContractTests.cs` · Lane=unit · RetriesCountOnce · LostOutcomes · EmptyCohort · ReplayAtCutoff · ContractReplay · IntakeMembership
- PR 2 · `OutcomeCohortServiceTests.cs` · Lane=integration · RebuildParity · CohortMath · RetryCost · MissingUsage · CutoffReplay · RevokedSnapshot · ActorSpoof · WorksheetLeak
- PR 3 · `OutcomeCohortPanelTests.cs` · Lane=integration · PerformanceDetailPrimary · PerformanceDetailBoundary · PerformanceDetailInbox · PerformanceDetailDesktop · PerformanceDetailRollback · FirstOfflineVisit · NativeAccess · InspectEvidence · PilotReplay · DecisionState · CurrentDecision

## Handoff and response

Verification PR 1 adds `src/Sindri/Aw.Sindri.Core/Outcomes/OutcomeLink.cs:1` with caseId, itemId, optional cardId and cardVersion, resultId, revision, decisionId, inputDigest and handsOff. PR 2 binds the stable intake case to the item and any later card. PR 3 adds one non-positional link at `src/Sindri/Aw.Sindri.Core/Boards/BoardCardView.cs:8` and one shared question factory at `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:19`. Project via `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39`. Needs You opens ItemSheet until Boards exists. Navigation never answers a question. Require the human token and current version for owner decisions.

PR 2 extends `sindri wf run-show <run> --json` with nullable `outcomes.observability` containing `version,caseId,resultId,revision,state,reasonCode,definition,cutoff,eligible,measured,missing,excluded,verified,questionsRaised,answered,reopened,usageCoverage,elapsedMs`. Missing or unsupported data displays unknown. Keep the read exit unchanged. PR 3 uses the same response through the API.

## Switch

Verification PR 1 defines `repos[].outcomes` at `docs/csharp/sindri-profile.md:35`. Each packet documents its keys and checks drift via `scripts/check-profile-doc.mjs:27`. Verification PR 2 extends `src/Sindri/Aw.Sindri.Infrastructure/Profile/ProfileKeyText.cs:20` with a named repo selector. Test one matching block-style entry and refuse missing or duplicate names without rewriting the list. In the isolated demo fixture only, after configuring required inputs, enable aggregation and later disable it with the second command. Default off.

```sh
sindri profile set repos.demo.outcomes.observability true
sindri profile set repos.demo.outcomes.observability false
```

## Dependencies and recovery

PR 1 ships the cohort type and fixture definition only. Store each definition under `config/outcomes/metrics/verified-completion.v1.json:1` (new example) with id, version, eligibility, unit, horizon, minimumSample and digest. Freeze the selected definition at intake. PR 2 prints it via `sindri wf run-show <run> --json | jq '.outcomes.observability | {definition,version}'`.

There is no shared case column. Use the verification handoff to link `src/Sindri/Aw.Sindri.Core/Graph/Runs/WorkflowRun.cs:30` ItemId to the intake item and `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:18` Id through the explicit card mapping. A missing mapping stays unknown. Never equate a run ID with a case. Disable aggregation, run `sindri views rebuild` in the temporary home and compare source identities at the frozen cutoff. Recompute after enabling. RebuildParity checks rates and retained retries.

## Measures

PR 2 uses OutcomeMetricsWriter inside Sindri. Resolve the local state root and repo slug directly. The equivalent shell path is `$AW_DIR/roi/observability/metrics.jsonl`. Deduplicate by caseDigest, revision, metric and cutoff. Append schemaVersion, cohort, riskBand, templateRevision, eligible, observed, missing, numerator, denominator, positive, invalidPositive, heldAt, resolvedAt and labelStatus. Compute distinct questions raised and answered separately / eligible bugs. Include pending and reopened counts, verified completions and usage coverage. Also report invalid positives per positive and median resolved hold minutes with pending counts. Zero denominators stay unknown.

Start with a four-week baseline. ReceiptCheck reads signed or pinned results. EventReplay independently reconstructs outcomes from ordered events. The writer joins both keyed verdicts in the local worksheet automatically. Leave conflicts unknown. Only the repository owner adjudicates ambiguous corrections using the human-token action opened from Needs You. No manual calibration labels. Inspect with `jq -c '{metric,numerator,denominator,missing,labelStatus}' "$AW_DIR/roi/observability/metrics.jsonl"`. Record numbered exceptions with date, owner and reason in the packet’s `status.md` Decisions section.

## Refusals

PR 2 supplies these operation results. Exit is the status of the proposed fixture checker on unexpected refusal (0 on a match). An expected negative control passes its test. Keep `SND-OUT-106` as the fixture diagnostic and attach the domain code as structured detail. Authentication failures always return SND-AUTH-002 before domain checks. Existing read verbs and the .NET test runner keep their own exits.

| Code | Reason | HTTP | Exit |
|---|---|---|---|
| SND-OBS-001 | missing usage | 424 | 1 |
| SND-OBS-002 | cutoff page failure | 503 | 1 |
| SND-OBS-003 | budget exhausted | 429 | 1 |

## Independent review mapping

Claude developer experience findings in source order · 1 tests · 2/7/8 order · 3/4/10 dependencies · 5 switch · 6 response · 9 measures · 11 refusals.
