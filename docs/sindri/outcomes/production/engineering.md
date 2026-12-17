## Pilot boundary

Start with local replay of synthetic release events and observations. Enable read-only probes only after owner configuration and source, credential and destination isolation tests pass.

## Authority and trust

**Incident authority.** Only the current per-start human token can answer an incident decision. Reject session actors with SND-AUTH-002 before signaling or recording. The inbox links to the decision. An answer grants no deployment or rollback permission.

**Release authority.** Accept only an authenticated deployment-provider event as the release manifest. Verify its account, environment and artifact binding. An owner-only threshold verb pins the policy digest and release owner before the first observation. Changes start a new evaluation.

**Probe credentials.** Only the dedicated read-only probe adapter retrieves a scoped token from the connection keychain. Attach it after verifying the pinned HTTPS host and address. Refuse redirects and caller-provided credentials. Never pass the token through GraphHttpClient, the shared HTTP block, prompts, logs or evidence.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** Require #5222 deployment receipts and provider release manifest before PR 1. Only Sindri Core owns DeploymentObservation. Forge CheckRun remains CI-only. Observability owns all rates. PR 2 adds ProviderMetricsReader.Read(connection, probeId, deployment, window, cursor) returning bounded aggregate counts, revision, watermark and continuation. Enforce ReadOnlyProbePolicy before sending with MaxRedirects set to zero, GET only and a pinned route. Reject deploy operations. The example uses 30 edits (agent default) in 24 hours (agent default) until owner configuration.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.production true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The sparse fixture has eight eligible edits (agent default). The zero-loss bound is an agent default. Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `breach(connection, deploymentAttempt, artifact, environment, requirement, cohort, window, probeRevision, policyDigest)`.

| Crash point | Recovery |
|---|---|
| After provider read | Repeat the same read-only window and compare source revision. |
| After observation append | Resume the cursor without adding the same samples twice. |
| After answer commit | Redeliver the stored answer to Temporal until acknowledged. Never record a new human answer on retry. |

## Claude review resolution

- Security 1 — Incident authority. Test `IncidentSession`.
- Security 2 — Release authority. Test `ManifestReplay`.
- Security 3 — Probe credentials. Test `TokenIsolation`.
- Architecture 1 — Prerequisites.
- Architecture 2 — Prerequisites.
- Architecture 3 — Questions.
- Architecture 4 — Baseline.
- Architecture 5 — Ownership.
- Architecture 6 — Commit.
- Architecture 7 — Questions.
- Architecture 8 — Prerequisites.
- Architecture 9 — Questions.
- Architecture 10 — Prerequisites.
- Architecture 11 — Defaults.
- Architecture 12 — Prerequisites.
- Architecture 13 — Ownership.
- Architecture 14 — Version.
- Architecture 15 — Switch.
- Architecture 16 — Recovery.
- Architecture 17 — Defaults.
