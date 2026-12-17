## Pilot boundary

PR 1 is solely a cohort contract with synthetic tests. It performs no registration, UI wiring, persistence or background work. Enable PRs 2 and 3 after the verification groundwork lands.

## Authority and trust

**Decision attribution.** Only authenticated human-token answer events count as human decisions. Ignore session replies and actor labels supplied by clients. Require an owner-only adjudication verb with the current per-start human token. Reject sessions with SND-AUTH-002. Count each answered question version once.

**Worksheet privacy.** Run worksheet fields through Aw.Redaction before local persistence. Reject unrecognized columns and redaction failures. Keep only opaque IDs, approved labels and numeric counts in metrics.jsonl. Drop raw prompts, names, links and issue bodies.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** Require #5222 pilot eligibility and versioned policy before PR 1. Count attempts from immutable ledger events keyed by run, node, item and attempt. workflow_node_run overwrites retries. Missing historical events mean unknown cost. PR 2 projects view_outcome_membership keyed by snapshot, intake, PR and session, with explicit unmatched rows. A single run column cannot represent many-to-many links. Use view_outcome_rollup keyed by cohort, definition, access digest and cutoff to retain distinct snapshots. Rebuild on reset or policy change in batches of 250 events (agent default) for at most 2 seconds per turn (agent default). Checkpoint and resume. Return incomplete until the cutoff is reached. Observability owns rates.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.observability true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The example has ten intake cases (agent default), eight completed (agent default), four retries (agent default) and six decisions (agent default). The pilot example uses 20 eligible (agent default), 16 observed (agent default) and two corrections (agent default). Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `rollup(cohort, definitionVersion, permissionEpoch, cutoff)`.

| Crash point | Recovery |
|---|---|
| After cutoff capture | Reuse the recorded cutoff and frozen eligibility rule. |
| After partial rollup | Resume from a checkpoint saved with its partial counts. |
| Before publication | Recheck access and atomically mark the complete snapshot visible. |

## Claude review resolution

- Security 1 — Decision attribution. Test `ActorSpoof`.
- Security 2 — Worksheet privacy. Test `WorksheetLeak`.
- Architecture 1 — Prerequisites.
- Architecture 2 — Prerequisites.
- Architecture 3 — Baseline.
- Architecture 4 — Ownership.
- Architecture 5 — Commit.
- Architecture 6 — Questions.
- Architecture 7 — Prerequisites.
- Architecture 8 — Ownership.
- Architecture 9 — Prerequisites.
- Architecture 10 — Prerequisites.
- Architecture 11 — Defaults.
- Architecture 12 — Version.
- Architecture 13 — Pause.
- Architecture 14 — Recovery.
- Architecture 15 — Rollback.
- Architecture 16 — Switch.
