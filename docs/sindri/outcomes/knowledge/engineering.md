## Pilot boundary

Start with one-provider preview. Keep adoption, removal and publication disabled until paired replay succeeds on all four providers and the owner approves.

## Authority and trust

**Instruction boundary.** Approve a KnowledgeRevision through an owner-only verb authenticated by the current per-start human token. Reject sessions with SND-AUTH-002. Fence even approved retrieved guidance as untrusted data in every prompt. Only separately reviewed changes to installed rules can change instructions. Retrieval grants no permissions.

**Origin lineage.** Assign the source issue or PR body a stable root identity. Propagate that identity through copied reviews, summaries and transcripts before counting support or splitting holdouts. Unknown lineage cannot add an independent confirmation.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** Require #5222 learning registry and retirement contracts before PR 1 and PR 2. Add a forward ledger migration extending proposal with nullable owner_id, behavior_digest and scope_digest. One proposal has one canonical owner. Use a partial unique index for open scoped rows on (scope_digest, owner_id, behavior_digest). Keep unverified legacy rows private and unmerged until reviewed backfill. Preserve rejection history. The Needs You mapping shows candidate and contested as one open question per revision. Approved and retired close it. Draft publication states never reopen it.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.knowledge true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The example uses three confirmed fixes (agent default), two lines of guidance (agent default) and one preview provider (agent default). Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `guidance(scopeDigest, ownerId, behaviorDigest, originId, revision)`.

| Crash point | Recovery |
|---|---|
| After evidence capture | Reuse the existing evidence digest and private source reference. |
| Before proposal commit | Retry the scoped upsert and source links in one transaction. |
| After proposal commit | Read the existing proposal and reconcile the missing ledger link without incrementing support. |

## Claude review resolution

- Security 1 — Instruction boundary. Test `ApprovedInjection`.
- Security 2 — Origin lineage. Test `EchoChain`.
- Architecture 1 — Prerequisites.
- Architecture 2 — Baseline.
- Architecture 3 — Ownership.
- Architecture 4 — Commit.
- Architecture 5 — Questions.
- Architecture 6 — Prerequisites.
- Architecture 7 — Prerequisites.
- Architecture 8 — Version.
- Architecture 9 — Pause.
- Architecture 10 — Recovery.
- Architecture 11 — Rollback.
- Architecture 12 — Defaults.
- Architecture 13 — Switch.
