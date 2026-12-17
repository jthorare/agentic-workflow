## Pilot boundary

Start with advisory comparisons only. Enable blocking per repository only after concurrent admission, cycle, authorization and stale-answer tests pass and both plans have verified approvals.

## Authority and trust

**Claim authority.** A session-declared claim produces an advisory and at most one owner question. It cannot create, extend or release a sibling hold. Require both exact owner-approved plan revisions, verified incompatible operations and current authority before changing holds. Record approval as a per-start human-token ledger event. Revalidate on every reconciliation, including rollback.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** PR 1 keys claims by repository and semantic ID without card identity. Gate PR 3 only on #5247. Treat #5253 grouping as optional. Add a rebuildable views.db projection view_project_claims keyed by repository, semantic ID, project and revision. Many active projects can share one target. A card column cannot represent that relation. Index the first two fields. On migration or reset replay ledger batches to a fixed cursor, checkpoint each page and suppress clearance while behind. No claim lease of its own.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.coordination true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The admission test uses two writers (agent default) and a three-project cycle (agent default). Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `comparison(repoId, semanticId, orderedProjectRevisionPair, operationDigest)`.

| Crash point | Recovery |
|---|---|
| After scan | Discard an incomplete projection and resume at the last committed page. |
| Before admission | Revalidate the graph generation and authorities inside the write transaction. |
| After commit | Return the recorded comparison and reconcile the existing question. |

## Claude review resolution

- Security 1 — Claim authority. Test `UnapprovedClaim`.
- Architecture 1 — Prerequisites.
- Architecture 2 — Baseline.
- Architecture 3 — Ownership.
- Architecture 4 — Commit.
- Architecture 5 — Questions.
- Architecture 6 — Pause.
- Architecture 7 — Version.
- Architecture 8 — Prerequisites.
- Architecture 9 — Ownership.
- Architecture 10 — Prerequisites.
- Architecture 11 — Recovery.
- Architecture 12 — Rollback.
- Architecture 13 — Defaults.
- Architecture 14 — Switch.
