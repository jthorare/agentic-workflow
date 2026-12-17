## Pilot boundary

After the cohort contract, this packet owns shared receipt and decision wiring. Start with approved fixture replay. Keep mutation disabled until sandbox isolation, producer authentication and control failures pass independent replay.

## Authority and trust

**Decision authority.** AnswerQuestion checks the stored question kind on every route. Accepting a performance miss or intentional behavior change requires the current per-start human token. Reject sessions with SND-AUTH-002 before recording or signaling. A D-number identifies that ledger answer, bound to the requirement and target. Markdown cannot waive a check.

**Receipt identity.** The trusted runner reads the run, node and item IDs from IWorkflowRunStore and compares the expected producer with the authenticated launch. Reject mismatches before freeze. Database seed provenance alone cannot attest a producer. For aw-packets freeze --by owner, require a live Sindri human-token check bound to the packet digest before writing. Refuse offline, session or expired credentials. A freeze never constitutes approval.

**Sandbox source.** Take commands and the oracle from the approved base revision. Use ISandboxLaunch for each mutant with networking disabled, no credentials and a disposable checkout. Fail closed when sandbox setup is unavailable. Release in all exit paths.

**Artifact safety.** Before freeze, pass test output and serialized seeds through Aw.Redaction. Decode screenshots, remove metadata, scrub recognized text with Aw.Redaction and mask corresponding pixels. Reject unsupported formats or uncertain redaction. Freeze only the scrubbed bytes and their digest. Remove transient originals.

## Integration contract

**Baseline.** Boards code starts at 2c0b51e266 (#4916, marked unbuilt). Gate PR 1 on a passing build of that baseline integrated with 46b9eed53d. #4912 describes the product only.

**Prerequisites.** Require #5222 approved scope and proof contracts before PR 1. Reference ProofLinks.Evidence at line 31. Verification owns the initial shared registration and card guard.

**Ownership.** Merge the observability cohort contract first. Verification then owns EventCatalog.cs:9, NeedsYouProjection.cs:39, GetWorkflowRunService and ReviewPageView.axaml:87–101. Follow verification with observability runtime and UI, coordination, composition, knowledge and production in order. Rebase each extension on that owner. Coordination owns WorkflowsPage.axaml first. Composition rebases on it.

**Version.** Verification adds PayloadVersion to EventCatalogEntry and validates it at decode separately from the envelope. Preserve known legacy formats. Quarantine unknown versions before any effect.

**Commit.** Pass expectedSequence to Append. In SqliteLedger.Record compare the current head within the lease-checked write transaction. On drift reload the projected card through the new head, check revision and retry. Never rely on a view alone.

**Pause.** RequireActiveCard checks HandsOff after projection catch-up in AnswerQuestionService, workflow start and RunWorkflowBlock dispatch. Refuse paused or unreadable cards before any answer or new effect.

**Questions.** Key both the question and WorkflowAnswered by card ID, decision ID and revision. AnswerQuestionService checks actor, authority and revision before durable append. AlreadyRecorded must match the answer digest. Reject conflicting answers. Deliver only after commit. On restart replay pending signals with the same key and deduplicate at the Temporal receiver.

**Switch.** The repository owner sets repos.demo.outcomes.verification true or false. Default off. Disabling stops new work and preserves history.

**Rollback.** Disable first. Revert PR 3, then PR 2, then PR 1. Retain readers until dependent packets drain. PR 1 alone emits nothing and injects no guidance.

**Defaults.** The fixture has four checks (agent default), three passing (agent default) and two save orders (agent default). Source lines, issue IDs and measured model counts are references.

## Recovery

Decision key `proof(scopeDigest, requirement, diffDigest, scenario, attempt, probeRevision)`.

| Crash point | Recovery |
|---|---|
| After claim | Resume only the same frozen scenario and runner. |
| After external call | Read the authenticated run and scrubbed artifacts. Missing evidence remains unknown. |
| Before append | Compare the current target and retry the identical receipt digest. |

## Claude review resolution

- Security 1 — Decision authority. Test `OwnerException`.
- Security 2 — Receipt identity. Test `FalseProducer`.
- Security 3 — Sandbox source. Test `HostileHead`.
- Security 4 — Artifact safety. Test `ArtifactLeak`.
- Architecture 1 — Prerequisites.
- Architecture 2 — Baseline.
- Architecture 3 — Ownership.
- Architecture 4 — Commit.
- Architecture 5 — Questions.
- Architecture 6 — Pause.
- Architecture 7 — Version.
- Architecture 8 — Prerequisites.
- Architecture 9 — Ownership.
- Architecture 10 — Recovery.
- Architecture 11 — Rollback.
- Architecture 12 — Defaults.
- Architecture 13 — Switch.
