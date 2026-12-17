# Developer contract · KnowledgeRevision

Proposed changes against `46b9eed53d`. New paths start at line 1. These additions govern the three cards.

## Landing order

Merge one PR at a time. Observability 1 defines the cohort only. Then verification 1–3, observability 2–3, coordination 1–3, composition 1–3, knowledge 1–3 and production 1–3. Rebase before touching the event catalog, run store, run response or overlapping Workflows and Reviews panels. Verification owns shared edits once. Later packets register one extension each.

## PR changes and tests

| PR | Path | Contract |
|---|---|---|
| 1 | `src/Sindri/Aw.Sindri.Core/Outcomes/KnowledgeRevision.cs:1` (new) | Pin version 1. Round-trip `tests/Aw.Sindri.Tests/Golden/Outcomes/KnowledgeRevision.v1.json:1` (new). Reject unknown versions. |
| 1 | `src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs:9` | Append this private contract in landing order. Defer observability runtime wiring to PR 2. |
| 1 | `docs/csharp/sindri.md:1` | Document schema and rollback. Review `deps.yaml:336` on new edges. No new environment keys. |
| 2 | `src/Sindri/Aw.Sindri.Features/GetProposal/GetProposalService.cs:12` | Produce the versioned response below. Test stale input and disabled state. |
| 2 | `src/Sindri/Aw.Sindri.Infrastructure/Outcomes/OutcomeMetricsWriter.cs:1` (new in verification) | Append the local measures below. Replay twice and compare unique keys. |
| 3 | `src/Sindri/Aw.Sindri.Ui/Views/Item/ItemSheet.axaml:59` | Open the linked result and compare each field against the captured response. Test offline return and stale answers. |

Under `tests/Aw.Sindri.Tests/Outcomes/`, create these files at line 1. Apply the listed Lane trait and `Outcome=knowledge` to every test. Keep the pilot harness separate.

- PR 1 · `KnowledgeRevisionContractTests.cs` · Lane=unit · RetiredFactStaysHidden · ChangedSource · ConflictingAdvice · ScopeIsolation · ContractReplay · PairedManifest · EchoChain
- PR 2 · `KnowledgeRevisionServiceTests.cs` · Lane=integration · SharedOrigin · SourceRemoved · RetireWithControl · NoPrivateExport · UntrustedExcerpt · ApprovedInjection
- PR 3 · `KnowledgeRevisionPanelTests.cs` · Lane=integration · DeletionEvidencePrimary · DeletionEvidenceBoundary · DeletionEvidenceInbox · DeletionEvidenceDesktop · DeletionEvidenceRollback · FirstOfflineVisit · NativeAccess · InspectEvidence · PilotReplay · DecisionState · CurrentDecision

## Handoff and response

Verification PR 1 adds `src/Sindri/Aw.Sindri.Core/Outcomes/OutcomeLink.cs:1` with caseId, itemId, optional cardId and cardVersion, resultId, revision, decisionId, inputDigest and handsOff. PR 2 binds the stable intake case to the item and any later card. PR 3 adds one non-positional link at `src/Sindri/Aw.Sindri.Core/Boards/BoardCardView.cs:8` and one shared question factory at `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:19`. Project via `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouProjection.cs:39`. Needs You opens ItemSheet until Boards exists. Navigation never answers a question. Require the human token and current version for owner decisions.

PR 2 extends `sindri proposal show <id> --json` with nullable `outcomes.knowledge` containing `version,caseId,resultId,revision,state,reasonCode,ruleId,scopeDigest,supportCount,contradictions,providerResults,replacement,remainingConsumers,rejectionState`. Missing or unsupported data displays unknown. Keep the read exit unchanged. PR 3 uses the same response through the API.

## Switch

Verification PR 1 defines `repos[].outcomes` at `docs/csharp/sindri-profile.md:35`. Each packet documents its keys and checks drift via `scripts/check-profile-doc.mjs:27`. Verification PR 2 extends `src/Sindri/Aw.Sindri.Infrastructure/Profile/ProfileKeyText.cs:20` with a named repo selector. Test one matching block-style entry and refuse missing or duplicate names without rewriting the list. In the isolated demo fixture only, after configuring required inputs, enable nomination and injection and later disable it with the second command. Default off.

```sh
sindri profile set repos.demo.outcomes.knowledge true
sindri profile set repos.demo.outcomes.knowledge false
```

## Dependencies and recovery

PR 2 gates both injection and nomination. Document `repos[].outcomes.sourceWindows` in the profile reference. Default empty. In the disposable profile set `sindri profile set repos.demo.outcomes.sourceWindows.reviewDays 7` before enabling. Permit only explicitly selected sources and a bounded 1–90 day window. Keep rejected matches suppressed across replay.

Place synthetic lost-edit and valid-overwrite cases in `evals/addressReview/behaviour/retire-save-v1/fixture.sh:1` with sibling case.yaml and graders. After implementation run `bash scripts/skill-evals.sh --skills addressReview --kind behaviour` for the existing harness. Promotion separately requires paired real results on all four providers. Fixture success alone never authorizes removal.

## Measures

PR 2 uses OutcomeMetricsWriter inside Sindri. Resolve the local state root and repo slug directly. The equivalent shell path is `$AW_DIR/roi/knowledge/metrics.jsonl`. Deduplicate by caseDigest, revision, metric and cutoff. Append schemaVersion, cohort, riskBand, templateRevision, eligible, observed, missing, numerator, denominator, positive, invalidPositive, heldAt, resolvedAt and labelStatus. Compute duplicate rules / frozen audited rules. Audit each in-scope active rule ID once at intake, including missing evidence as unknown. Track additions and removals separately. Also report invalid positives per positive and median resolved hold minutes with pending counts. Zero denominators stay unknown.

Start with a four-week baseline. ReceiptCheck reads signed or pinned results. EventReplay independently reconstructs outcomes from ordered events. The writer joins both keyed verdicts in the local worksheet automatically. Leave conflicts unknown. Only the repository owner adjudicates ambiguous corrections using the human-token action opened from Needs You. No manual calibration labels. Inspect with `jq -c '{metric,numerator,denominator,missing,labelStatus}' "$AW_DIR/roi/knowledge/metrics.jsonl"`. Record numbered exceptions with date, owner and reason in the packet’s `status.md` Decisions section.

## Refusals

PR 2 supplies these operation results. Exit is the status of the proposed fixture checker on unexpected refusal (0 on a match). An expected negative control passes its test. Keep `SND-OUT-104` as the fixture diagnostic and attach the domain code as structured detail. Authentication failures always return SND-AUTH-002 before domain checks. Existing read verbs and the .NET test runner keep their own exits.

| Code | Reason | HTTP | Exit |
|---|---|---|---|
| SND-KNOW-001 | provider unavailable | 503 | 1 |
| SND-KNOW-002 | revoked source | 409 | 2 |
| SND-KNOW-003 | rejected nomination | 409 | 2 |
| SND-KNOW-004 | private export | 403 | 2 |

## Independent review mapping

Claude developer experience findings in source order · 1 tests · 2/6 order · 3 switch · 4/7 dependencies · 5 response · 8 measures · 9 refusals.
