---
aw-doc: 1
id: sindri-control-plane-hardening-tdd
kind: tdd
title: "Sindri Control Plane Hardening: Filtered PR Watch, Approvals, Worktrees & Routing"
status: draft
generated: write_packet.py
source-sha256: 37d601037435a885d7ad8a4fffd9ee0de9a6d92127fe6e1c07c81c9be0303b7f
repos: [jthorare/agentic-workflow]
---

# Sindri Control Plane Hardening: Filtered PR Watch, Approvals, Worktrees & Routing

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI & Baseline: Six Measured Failure Modes

See [tdd.html#roi](tdd.html#roi).

## Architecture: Signal Gating, Single-Use Approvals & Deterministic Concurrency

See [tdd.html#architecture](tdd.html#architecture).

## Detailed Design: Worktree Pools, Collision Radar, Cache-Safe Routing & Visual Proofs

See [tdd.html#design](tdd.html#design).

## Requirements

See [tdd.html#requirements](tdd.html#requirements).

## PR Order & Closing Sweeps

See [tdd.html#prs](tdd.html#prs).

## Questions

See [tdd.html#questions](tdd.html#questions).

## Decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 PrWatchEventFilter, 90s debounce & pr_wait blocking primitive

### Ph2 Owner/Minion inbox split, 5-line ColdSwitchBrief, single-use ApprovalToken & human-only AnswerQuestionService

### Ph3 OneOffWorktrees origin/main default, reuse-clean pool & profile WIP caps

### Ph4 Layer-0 file & Terraform-root WorktreeCollisionRadar

### Ph5 Wire ModelPicker into GraphWorkflow, risk floors, PromptCacheSwitchGuard & cache-read budget fix

### Ph6 Inline PNG/SVG/HTML artifact preview in DecisionSheet, sindri artifact attach --pr & git livingDocs

### Ph7 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph8 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When a GitHub PR comment originates from a noisy bot or matches an anchored planning acknowledgment prefix, the poller shall drop the comment before waking any workflow or agent session.
- **REQ-2** While non-terminal check or review events arrive for the same PR head commit within 90 seconds, the control plane shall coalesce them into a single wake delivery while flushing merge and close events immediately.
- **REQ-3** When an agent needs to wait for PR checks or reviews, the control plane shall expose a durable pr_wait primitive so the agent executes zero shell sleep loops.
- **REQ-4** When an agent session invokes AnswerQuestionService or workflow_answer for an owner-channel approval, the control plane shall reject the call with SND-AUTH-002 and leave the approval token unconsumed.
- **REQ-5** When a human redeems a single-use apr_<ulid> approval token, the ledger store shall atomically mark it consumed once and reject every duplicate or expired attempt with SND-APR-409 or SND-APR-410.
- **REQ-6** When a handoff or cold session switch is created, the control plane shall require a five-line ColdSwitchBrief covering goal, current state, open files, next action, and blockers.
- **REQ-7** When a one-off worktree is created without an explicit base ref, OneOffWorktrees shall branch from refs/remotes/origin/main and support clean idle pool reuse in under 200 milliseconds.
- **REQ-8** While active agents reach limits.max_active_agents or open pull requests reach limits.max_open_prs, the launcher shall place new agent dispatches in backpressure wait rather than failing the run.
- **REQ-9** When two active worktrees modify overlapping files or target the same exclusive Terraform root directory, the Layer-0 collision radar shall emit a collision.detected event and block conflicting Terraform-root dispatches with SND-WT-011.
- **REQ-10** Where a graph workflow node carries iac:terraform, prod:destroy, or security:auth risk tags, ModelPicker shall enforce a Strong tier floor even when adaptive picking is disabled.
- **REQ-11** If a resumed session holds at least 50,000 cached prefix tokens, PromptCacheSwitchGuard shall block mid-session model downgrades and record the hold reason on the pick event.
- **REQ-12** The run token budget and spend ledger shall weight cache-read tokens at 0.10x of fresh input tokens rather than 1.0x raw input or 0.0x omitted reads.
- **REQ-13** When a pending decision includes PNG, SVG, or HTML artifacts, DecisionSheet shall render sanitized offline previews above the action buttons and strip scripts and external network references.
- **REQ-14** Where a repository defines workflow.docs.livingDocs globs, the library sync service shall index matching markdown files under infra/projects/**/*.md while honoring index.denyPaths.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | `PrWatchEventFilter_DropsLinearMintlifyAndPlanningComments`: verifies bot ack comments and `"⏳ Planning..."` bodies are dropped while substantive review comments pass. | Ph1 |
| TP-2 | `PrWatchEventFilter_KeepsHumanCommentsMentioningBots`: verifies a human reviewer quoting `"⏳ Planning..."` in a review body is not dropped. | Ph1 |
| TP-3 | `GitHubEventPoller_CoalescesBurstWithin90Seconds`: verifies 5 check-run and review events on one PR within 90s produce one coalesced delivery, while `github.pr.merged` flushes immediately. | Ph1 |
| TP-4 | `GraphWorkflow_PrWaitParksWithoutPollingAndReplaysCleanly`: verifies `"pr_wait"` parks deterministically in Temporal and wakes on matching PR state change or timeout. | Ph1 |
| TP-5 | `PrWaitTool_BlocksUntilGreenOrTimeout`: verifies the `pr_wait` MCP tool returns structured PR status without spawning a shell sleep. | Ph1 |
| TP-6 | `AnswerQuestionService_RejectsAgentSessionOnOwnerChannelWithSndAuth002`: verifies launched and external sessions get `SND-AUTH-002` and leave the `apr_<ulid>` token unconsumed. | Ph2 |
| TP-7 | `ApprovalTokenStore_ConsumesExactlyOnceUnderConcurrency`: fires 16 concurrent redeem calls against one `apr_<ulid>` in SQLite and verifies 1 succeeds and 15 fail with `SND-APR-409`. | Ph2 |
| TP-8 | `ApprovalTokenStore_RejectsExpiredAndMismatchedSubject`: verifies TTL expiry returns `SND-APR-410` and subject hash drift invalidates redemption. | Ph2 |
| TP-9 | `NeedsYouProjection_SeparatesOwnerAndMinionChannels`: verifies minion coordination nodes never clutter the owner `NeedsYou` queue. | Ph2 |
| TP-10 | `CreateHandoffItemService_RequiresFiveLineColdSwitchBrief`: verifies missing or malformed handoff briefs fail validation while valid 5-line briefs persist intact. | Ph2 |
| TP-11 | `OneOffWorktrees_DefaultsToOriginMainNotLocalHead`: checks out a feature branch in the main repo and verifies `OneOffWorktrees.Make` bases the new worktree on `refs/remotes/origin/main`. | Ph3 |
| TP-12 | `CreateWorktreeService_ReuseCleanRecyclesIdleTreeUnder200ms`: verifies a clean idle worktree is reassigned and switched in <200ms while a dirty worktree is never recycled. | Ph3 |
| TP-13 | `CreateWorktreeService_ReuseCleanRejectsConcurrentDoubleClaim`: verifies two parallel `reuse-clean` requests against one idle worktree never receive the same checkout path. | Ph3 |
| TP-14 | `AgentNodeLaunching_BackpressuresAtFiveAgentsOrSevenOpenPrs`: verifies the 6th active agent and 8th open-PR launch enter backpressure wait until a slot frees. | Ph3 |
| TP-15 | `SindriProfile_OmitsLimitsWhenNullPreservingHash`: verifies existing profiles without `limits:` keep identical canonical SHA-256 hashes. | Ph3 |
| TP-16 | `WorktreeCollisionRules_DetectsOverlappingModifiedFiles`: verifies two active worktrees touching `src/Api/Auth.cs` produce a `Warning` collision with exact path attribution. | Ph4 |
| TP-17 | `WorktreeCollisionRules_FlagsExclusiveTerraformRootAsBlocking`: verifies two worktrees modifying files under `infra/envs/prod/` (containing `backend.tf`) produce a `Blocking` collision. | Ph4 |
| TP-18 | `WorktreeCollisionRules_TreatsSharedTerraformModuleAsWarning`: verifies overlapping edits in `infra/modules/vpc/` emit a `Warning` rather than a hard Terraform-root block. | Ph4 |
| TP-19 | `WorktreeCollisionRadarService_DeduplicatesRepeatedTicks`: verifies two consecutive 30s ticks with unchanged file sets append only one `collision.detected` ledger event. | Ph4 |
| TP-20 | `AgentNodeLaunching_BlocksConflictingTerraformRootWithSndWt011`: verifies pre-dispatch refuses a second agent targeting a claimed Terraform root and returns `SND-WT-011`. | Ph4 |
| TP-21 | `ModelPicker_EnforcesStrongFloorForTerraformDestroyAndAuthTags`: verifies `iac:terraform`, `prod:destroy`, and `security:auth` resolve to `ModelTier.Strong` even when `workflow.agent.pick` is `off`. | Ph5 |
| TP-22 | `PromptCacheSwitchGuard_BlocksDowngradeAbove50kCachedPrefix`: verifies a session with 226,000 cached prefix tokens holds its active model instead of downgrading mid-turn, while upward escalation for risk still succeeds. | Ph5 |
| TP-23 | `AgentNodeLaunching_WiresModelPickerBehindTemporalPatch`: verifies new `GraphWorkflow` agent nodes invoke `ModelPicker` and record `model.picked`, while legacy replay histories bypass it cleanly. | Ph5 |
| TP-24 | `LedgerAgentSessions_WeightsCacheReadsAtTenPercent`: verifies 200,000 cache-read tokens + 10,000 fresh input + 5,000 output counts as 35,000 weighted tokens (not 215,000 or 15,000). | Ph5 |
| TP-25 | `NodeRunUsage_ReadsLegacyAndWeightedJson`: verifies `NodeRunUsage.Tokens` parses both legacy `{"tokens":N}` and new weighted JSON identically. | Ph5 |
| TP-26 | `DecisionSheetViewModel_RendersPngSvgAndSanitizedHtmlPreviews`: verifies attached PNG, SVG, and HTML artifacts bind cleanly and clear when the decision clears. | Ph6 |
| TP-27 | `ArtifactSanitizer_StripsScriptTagsAndExternalRefsFromSvgAndHtml`: verifies `<script>`, `onload=`, `<foreignObject>`, and `https://` image hrefs are stripped before storage or PR upload. | Ph6 |
| TP-28 | `ArtifactAttachCommand_PostsIdempotentMarkerCommentToPr`: verifies running `sindri artifact attach --pr 42` twice uploads once (`PullDelivery.AlreadyDelivered` on retry). | Ph6 |
| TP-29 | `ContextLibraryDocFacts_IndexesLivingDocsMatchingInfraProjectsGlob`: verifies `infra/projects/**/*.md` files appear in the library index with `kind: living-doc` while files in `index.denyPaths` are excluded. | Ph6 |
| TP-30 | `DecisionSheet_UiDriverSmoke_ShowsPreviewBeforeApproveButton`: verifies in `aw-ui-driver` that the artifact preview renders above `DecisionOptions` at 1280px and 390px without horizontal scroll. | Ph6 |
| TP-31 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph7 |
| TP-32 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph8 |
