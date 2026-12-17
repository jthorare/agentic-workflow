# Developer contract · ProjectClaim

Proposed changes against `46b9eed53d`. New paths start at line 1. These additions govern the three cards.

## Landing order

Merge one PR at a time. Observability 1 defines the cohort only. Then verification 1–3, observability 2–3, coordination 1–3, composition 1–3, knowledge 1–3 and production 1–3. Rebase before touching the event catalog, run store, run response or overlapping Workflows and Reviews panels. Verification owns shared edits once. Later packets register one extension each.

## PR changes and tests

| PR | Path | Contract |
|---|---|---|
| 1 | `src/Sindri/Aw.Sindri.Core/Outcomes/ProjectClaim.cs:1` (new) | Pin version 1. Round-trip `tests/Aw.Sindri.Tests/Golden/Outcomes/ProjectClaim.v1.json:1` (new). Reject unknown versions. |
| 1 | `src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9` | Append this private contract in landing order. Defer observability runtime wiring to PR 2. |
| 1 | `docs/csharp/sindri.md:1` | Document schema and rollback. Review `deps.yaml:336` on new edges. No new environment keys. |
| 2 | `src/Sindri/Aw.Sindri.Features/GetProject/GetProjectService.cs:20` | Produce the versioned response below. Test stale input and disabled state. |
| 2 | `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OutcomeMetricsWriter.cs:1` (new in verification) | Append the local measures below. Replay twice and compare unique keys. |
| 3 | `src/Sindri/Aw.Sindri.Ui/Views/Item/ItemSheet.axaml:59` | Open the linked result and compare each field against the captured response. Test offline return and stale answers. |

Under `tests/Aw.Sindri.Tests/Outcomes/`, create these files at line 1. Apply the listed Lane trait and `Outcome=coordination` to every test. Keep the pilot harness separate.

- PR 1 · `ProjectClaimContractTests.cs` · Lane=unit · ClaimReplay · DistinctOwners · ConflictingWindow · OrderIndependentKey · RevisedPlan · ContractReplay · ConcurrentAdmission · UnapprovedClaim
- PR 2 · `ProjectClaimServiceTests.cs` · Lane=integration · ClearStaleHold · UnrelatedNeighbors · OldReader · SymmetricReplay · PlanMoved · PartialAuthority
- PR 3 · `ProjectClaimPanelTests.cs` · Lane=integration · ClaimConflictPrimary · ClaimConflictBoundary · ClaimConflictInbox · ClaimConflictDesktop · ClaimConflictRollback · FirstOfflineVisit · NativeAccess · InspectEvidence · PilotReplay · DecisionState · CurrentDecision

## Handoff and response

Verification PR 1 adds `src/Sindri/Aw.Sindri.Core/Outcomes/OutcomeLink.cs:1` with caseId, itemId, optional cardId and cardVersion, resultId, revision, decisionId, inputDigest and handsOff. PR 2 binds the stable intake case to the item and any later card. PR 3 adds one non-positional link at `src/Sindri/Aw.Sindri.Core/Boards/BoardCardView.cs:8` and one shared question factory at `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:19`. Project via `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39`. Needs You opens ItemSheet until Boards exists. Navigation never answers a question. Require the human token and current version for owner decisions.

PR 2 extends `sindri project show <project> --json` with nullable `outcomes.coordination` containing `version,caseId,resultId,revision,state,reasonCode,claimId,projectRevision,siblingId,siblingRevision,target,operation,compatibilityWindow,hold,owner,releaseProof`. Missing or unsupported data displays unknown. Keep the read exit unchanged. PR 3 uses the same response through the API.

## Switch

Verification PR 1 defines `repos[].outcomes` at `docs/csharp/sindri-profile.md:35`. Each packet documents its keys and checks drift via `scripts/check-profile-doc.mjs:27`. Verification PR 2 extends `src/Sindri/Aw.Sindri.Infrastructure/Profile/ProfileKeyText.cs:20` with a named repo selector. Test one matching block-style entry and refuse missing or duplicate names without rewriting the list. In the isolated demo fixture only, after configuring required inputs, enable new comparisons and later disable it with the second command. Default off.

```sh
sindri profile set repos.demo.outcomes.coordination true
sindri profile set repos.demo.outcomes.coordination false
```

## Dependencies and recovery

PR 1 reads {caseId, itemId, cardId?, cardVersion, boardId?, projectId, projectRevision, groupId, siblingProjectIds, repositoryId, handsOff}. Pin both plan digests. New `src/Sindri/Aw.Sindri.Core/Outcomes/ClaimProjection.cs:1` folds approved claims into rebuildable `views.db.project_claims` keyed by project, revision, repository and canonical target. Bump `src/Sindri/Aw.Sindri.Core/Views/ViewSchema.cs:10` at landing. In the disposable home run `sindri views rebuild` twice and compare sorted claims and cursor in ClaimReplay.

PR 2 adds `src/Sindri/Aw.Sindri.Features/Outcomes/ClaimReconciler.cs:1`. On disable call ReconcileAsync for each automatic hold. Reread both plans and verification proof. Clear only superseded or proven compatible automatic holds by matching version. Keep manual holds and uncertainty. ClearStaleHold asserts one removal on replay and no release after a failed read.

## Measures

PR 2 uses OutcomeMetricsWriter inside Sindri. Resolve the local state root and repo slug directly. The equivalent shell path is `$AW_DIR/roi/coordination/metrics.jsonl`. Deduplicate by caseDigest, revision, metric and cutoff. Append schemaVersion, cohort, riskBand, templateRevision, eligible, observed, missing, numerator, denominator, positive, invalidPositive, heldAt, resolvedAt and labelStatus. Compute late conflicts / overlapping pairs and late conflicts / all confirmed conflicts with unknowns separate. Also report invalid positives per positive and median resolved hold minutes with pending counts. Zero denominators stay unknown.

Start with a four-week baseline. ReceiptCheck reads signed or pinned results. EventReplay independently reconstructs outcomes from ordered events. The writer joins both keyed verdicts in the local worksheet automatically. Leave conflicts unknown. Only the repository owner adjudicates ambiguous corrections using the human-token action opened from Needs You. No manual calibration labels. Inspect with `jq -c '{metric,numerator,denominator,missing,labelStatus}' "$AW_DIR/roi/coordination/metrics.jsonl"`. Record numbered exceptions with date, owner and reason in the packet’s `status.md` Decisions section.

## Refusals

PR 2 supplies these operation results. Exit is the status of the proposed fixture checker on unexpected refusal (0 on a match). An expected negative control passes its test. Keep `SND-OUT-102` as the fixture diagnostic and attach the domain code as structured detail. Authentication failures always return SND-AUTH-002 before domain checks. Existing read verbs and the .NET test runner keep their own exits.

| Code | Reason | HTTP | Exit |
|---|---|---|---|
| SND-CLAIM-001 | unresolved alias | 409 | 2 |
| SND-CLAIM-002 | stale plan | 409 | 2 |
| SND-CLAIM-003 | incomplete authority | 503 | 1 |

## Independent review mapping

Claude developer experience findings in source order · 1 tests · 2/7/8/9 order · 3/6/10 dependencies · 4 switch · 5 response · 11 measures.
