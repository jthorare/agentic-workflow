## Pilot boundary

Start with a read-only compiled preview for one existing bug-fix skill. Enable typed child dispatch only after budget, retry, authority and literal-binding tests pass.

## Authority and trust

**Execution consent.** Use an owner-only execution verb with the current per-start human token. Reject sessions with SND-AUTH-002. Needs You opens the compiled preview. Neither a generic AnswerQuestion nor the originating session can authorize dispatch.

**Approval record.** Record human approval in the ledger against the compiled graph digest, versions, permissions, repository and card revision. Compare before dispatch and each effect. A frozen packet, even the first freeze labeled --by owner, carries no execution authority.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** Require #5248 bindings, #5251 decisions, #5252 continuation and #4964 push authorization before enabling execution. Add expectedDigest to IWorkflowStore.Save and compare the canonical submitted graph digest and expected base revision inside the save transaction. Reject a mismatch before saving. Use WorkflowsPage.axaml:206 WorkflowActivate for activation. The template picker cannot approve execution.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.composition true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The budget test uses two children (agent default), six units each (agent default) and ten available units (agent default). Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `call(parentRun, node, item, childRevision, childDigest)`.

| Crash point | Recovery |
|---|---|
| Before starter.Start | Persist the pinned child revision, slug, digest, occurrence and derived child ID on the parent node row. Use an additive nullable binding field because mutable output may truncate. |
| After child creation | Lookup the pinned child ID. Never resolve ActiveRevision again or allocate another occurrence on uncertain delivery. |
| After start reply | Persist the join once and resume watching that child. |
| After result read | Validate and append the typed result digest once before exposing output. |

## Claude review resolution

- Security 1 — Execution consent. Test `SelfApproval`.
- Security 2 — Approval record. Test `FreezeSpoof`.
- Architecture 1 — Recovery.
- Architecture 2 — Prerequisites.
- Architecture 3 — Baseline.
- Architecture 4 — Ownership.
- Architecture 5 — Commit.
- Architecture 6 — Questions.
- Architecture 7 — Prerequisites.
- Architecture 8 — Prerequisites.
- Architecture 9 — Ownership.
- Architecture 10 — Version.
- Architecture 11 — Pause.
- Architecture 12 — Recovery.
- Architecture 13 — Rollback.
- Architecture 14 — Defaults.
- Architecture 15 — Switch.
