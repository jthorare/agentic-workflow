---
aw-doc: 1
id: sindri-clawban-boards-tdd
kind: tdd
title: "Sindri Clawban Boards, Harness Runtime, 4-Harness Memory Sync, Meta Integration & Always-On Remote"
status: draft
generated: write_packet.py
source-sha256: 341476478a1aa7626d69b6d554cf94bdd364ca80bd66cdcb956ef4d2cb09857f
repos: [jthorare/agentic-workflow]
---

# Sindri Clawban Boards, Harness Runtime, 4-Harness Memory Sync, Meta Integration & Always-On Remote

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Locked owner decisions (D1&ndash;D12) and open questions

See [tdd.html#decisions](tdd.html#decisions).

## Architecture, concurrency invariants, and data flow

See [tdd.html#architecture](tdd.html#architecture).

## Schema (views.db 0018–0019 · context.db 0038 · ledger.db 0025 · telemetry.db)

See [tdd.html#schema](tdd.html#schema).

## UI beautification, 9-tab TopBar budget, Wall mode, Remote/iOS & state contract

See [tdd.html#beautification](tdd.html#beautification).

## Error contract and contributor rails

See [tdd.html#errors-and-rails](tdd.html#errors-and-rails).

## Acceptance criteria (EARS)

See [tdd.html#scope](tdd.html#scope).

## PR order and closing sweeps

See [tdd.html#pr-order](tdd.html#pr-order).

## Failure modes, security, and rollout

See [tdd.html#risks](tdd.html#risks).

## Phases

### Ph1 Add run_skill block to GraphWorkflow with D7 push approval, input fencing, and waiting-skips-idle

### Ph2 Add sandbox-hardened opt-in CloveWorktrees and ship-loop block.yaml manifests

### Ph3 Board ledger, views.db 0018, context.db 0038, aw-meta projection, wired sindri linear CLI, and 4-harness Rex attribution

### Ph4 Clawban WCAG AA Avalonia theme, Work Board Hub, full Linear editors, and reusable EmbeddedTerminalPane

### Ph5 Add host-composed linear_move_state, board_settle, and aw-meta gate bridge blocks

### Ph6 Ship valid DAG board lifecycle templates (idea-to-pr, unrolled bug-to-pr, split pr-babysitter, pr-auto-settle)

### Ph7 Add host-composed triage_answer, owner-only standing-instructions/router-corrections, views.db 0019, and aw-meta owner queue bridge

### Ph8 Add sandbox-isolated Centralized Mate (snd-mate) with host-side secret forwarder and non-thrashing drawer

### Ph9 Wire mandatory 4-harness Sindri scaffolding and safe 2-tier self-healing protocol

### Ph10 Add loopback LLM Inference Proxy, Event Normalizer, claw-machine T0-T3 Router, Fail-Closed Billing Governor, and Quota/Router UI

### Ph11 Add Per-Session Tokenized Local MCP Gateway, Hardened Policy Compiler, and Symmetric 4-Harness Memory & Rule Compiler

### Ph12 Add Keyboard-First Multi-Pane Live Wall (Work -> Wall, G L) and aw-meta-Backed Rex Wall Sync

### Ph13 Add persistent Tailnet Remote Serve, One-Time QR Device Pairing, Browser PWA Head (/app), and Native Sindri iOS App (Aw.Sindri.Ui.iOS)

### Ph14 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph15 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When a workflow graph contains a run_skill node referencing a loaded skills/<name>/block.yaml block, the workflow engine shall enforce per-`(workflow, revision, specHash, repo, skillFolderSha)` owner push approval across all start/rerun/call paths, fence dynamic inputs, bound timeout &le; 48h, and route edges by mapped outcome.
- **REQ-2** While a run_skill session writes a non-empty waiting field to AW_RESULT_FILE, the workflow engine shall redact the text, project it into view_needs_you, skip the 120 s idle sweep, and keep the session joinable via EmbeddedTerminalPane or Rex.
- **REQ-3** Where a repo opts into worktrees.strategy: clove, LaunchWorktree shall invoke CloveWorktrees with --no-fetch --no-cd --no-setup --json --, emit <clone> RW before non-optional <clone>/.git RO overlay (passing git-meta-ro on hooks/config/config.worktree/packed-refs), execute commits via host git -c, refuse dirty removal with SND-WT-004, and fall back to GitWorktrees when unavailable.
- **REQ-4** When the owner opens Sindri, the app shall preserve all 9 top-level TopBar tabs (Search… and HealthPill preserved at 1000 px / 1.3x via TopBar.axaml.cs) while hosting Board | List | Wall (V, G B, G L; keeping G U on Setup) inside Work with ShellWindow fixed-page support.
- **REQ-5** When the owner creates/edits a Linear project, posts a project status update, edits a Linear issue, or replies to a comment thread via wired sindri linear or UI, the control plane shall enforce OwnerCaller.Refusal, apply the write with opened/LinearClientId and SND-LINEAR-409 conflict checks, and leave sindri project edit untouched.
- **REQ-6** While any Claude Code, Codex, Cursor, or Antigravity session or aw-meta lane runs in Rex or binds via self-only agent_bind, Sindri shall capture REX_BLOCK/AW_META_TEAM/AW_META_LANE via default-on fleet-state.sh, project meta.db read-only onto boards, and provide regex-validated Open in Rex degrading cleanly to >_ Peek on SND-BOARD-005.
- **REQ-7** When the owner enables Hands-off on a card, Sindri shall acquire ICardAutomationGate, cancel active automated runs on that card, and refuse workflow triggers, linear_move_state, and MCP mutations with SND-BOARD-003.
- **REQ-8** Where a board has auto_move enabled and a card is not Hands-off, valid DAG templates (bug-to-pr, idea-to-pr, pr-babysitter-*, pr-auto-settle) shall transition Linear states via linear_move_state, delegate local repo gates to meta_gate_run when configured, and settle strictly via owner-activated board_settle.
- **REQ-9** When a workflow or aw-meta team raises a low-risk ask_owner question, owner-activated inbox-triage shall settle via triage_answer against owner-only standing-instructions, restrict Reopen to held rows (SND-TRIAGE-002 on settled), and enforce SND-TRIAGE-001 on all high-risk and skill waiting rows.
- **REQ-10** When the owner toggles ⌘⇧M, Sindri shall open one persistent Centralized Mate drawer backed by a repo-less sandbox whose SindriPort is closed and routed exclusively through a host loopback forwarder injecting its verified launch secret into McpRouteMetadata-enforced RO MCP.
- **REQ-11** When any agent across Claude Code, Codex, Cursor, or Antigravity hits a degraded Sindri state (unless AW_SINDRI_DISABLE=1), its scaffolding shall run only the 3 allowlisted Tier-1 commands under a 5-min lockfile + depth guard, or write an Aw.Redaction-scrubbed local Tier-2 draft (excluding expected policy refusals).
- **REQ-12** When prompts run through Sindri's Harness Runtime, the loopback LLM Proxy and tokenized MCP Gateway shall enforce per-session bearer isolation, non-colliding human-only @up/@wrong routing strictly below the mutating risk floor with warm-cache stickiness, fail-closed 3-stage Billing Governor (atomic ReserveQuotaSlot, extra-usage strictly last), and rotating telemetry.db.
- **REQ-13** When papercut memories or rules are edited or learned in any of the 4 harnesses (Claude, Codex, Cursor, Antigravity), Sindri shall ingest them symmetrically into IMemoryStore (stripping managed markers for zero loops, deduped & redacted) and project bounded managed blocks back to all 4 harnesses plus live memory_search.
- **REQ-14** When the owner opens Work &rarr; Wall (G L) or runs sindri board wall, Sindri shall render 2–6+ dual-source tmux/Rex columns (max 6 visible WebSockets, per-pane paste buffers, bidi-sanitized headers) with stable pinned ⌘1–⌘9 + BringIntoView(), ⌘⌥←/⌘⌥→, ⌘⇧Z, F6 escape, and aw-meta-launch --viewer rex tiling.
- **REQ-15** When the owner enables sindri remote on and pairs a device once via sindri remote pair QR code, Sindri shall serve loopback 127.0.0.1 persistently over private Tailnet HTTPS gated by Tailscale-User-Login + revocable Keychain device tokens, enabling zero-CLI access from Aw.Sindri.Ui.iOS, /app PWA, and paired desktop sindri-ui.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | RunSkillBlockValidationTests: rejects unknown skill ids (with kebab-case hint), missing required inputs, missing/`> 48h` `timeout`, and unmapped edge outcome labels; passes `GraphBlockFenceTests` and in-process `sindri wf validate --skills`. | Ph1 |
| TP-2 | RunSkillExecutionForEachAndTestModeTests: proves outcome branching, `for_each` body execution, output interpolation, and fenced `sindri wf test` (without `--with-agents`). | Ph1 |
| TP-3 | RunSkillWaitingNeedsYouAndIdleTests: proves `waiting` text is redacted, projected into `view_needs_you`, and skipped by `IdleSessions` past 120 s. | Ph1 |
| TP-4 | RunSkillD7ParityAndSecurityTests: proves `RunWorkflowService`, `RerunWorkflowRunService`, `RunWorkflowBlock`, and `GraphAgentLoop` all enforce whole-folder SHA push approval, reject draft revisions for sessions (`SND-AUTH-002`), strip `github` egress on `pushes: false`, fence dynamic inputs, and reject host paths outside `$AW_DIR`/worktree/run dir. | Ph1 |
| TP-5 | CloveWorktreesContractTests: proves `clove new --no-fetch --no-cd --no-setup --json --` create, host-side `git -c` commit with RO `.git`, non-forced `clove remove --keep-branch`, and `SND-WT-004` on dirty tree. | Ph2 |
| TP-6 | CloveSandboxCanaryTests: proves `git-meta-ro` blocks writes to `.git/hooks/canary`, `.git/config`, `.git/config.worktree`, and `.git/packed-refs` on macOS Seatbelt and Linux Bubblewrap while allowing normal working-tree edits. | Ph2 |
| TP-7 | ShipLoopBlockManifestTests: validates all 6 new `block.yaml` files against `ISkillBlocks` and `sindri wf validate --skills`. | Ph2 |
| TP-8 | BoardViewStoreContractTests: passes full `ViewStoreContract` against both SQLite `0018` and `InMemoryViewRows` (including `handsoff = 1` integer filter). | Ph3 |
| TP-9 | CardAutomationGateConcurrencyTests: proves `SetCardFlags(hands_off=true)` atomically cancels in-flight card workflows and rejects concurrent launches (`SND-BOARD-003`). | Ph3 |
| TP-10 | LinearWriteCommandTests: proves wired `sindri linear project create\|edit\|update` and `sindri linear comment reply` enforce `OwnerCaller.Refusal`, `parentCommentId` ownership, and leave `sindri project edit` untouched. | Ph3 |
| TP-11 | FocusRexAndMetaProjectionTests: proves server-side regex rejects flag/Lua injection (`-C`, `-S`, `-e`), `rex version` + top-level `.session_id` parsing, `SND-BOARD-005` fallback, and read-only `meta.db` lane/gate/health projection. | Ph3 |
| TP-12 | BoardUiResponsiveAndA11yTests: headless Avalonia + `aw-ui-driver` tests verifying 9-tab `TopBar` at `1000 px / 1.3x`, `MinWidth=260`, `< 1200` sidebar collapse, `< 1600` sheet exclusion, `G B`/`G L`/`G U` chords, roving focus, and `SND-BOARD-005` -> `>_ Peek` toast. | Ph4 |
| TP-13 | LinearEditorUiTests: verifies `ProjectAddView`, `ProjectSheetView` plain-text updates, and `ThreadedCommentPanel` optimistic + error rollback flows. | Ph4 |
| TP-14 | EmbeddedTerminalPaneSourceTests: proves per-pane `"sindri-paste-<hash>"` isolation across 2 concurrent panes, adaptive dirty-frame throttling (no 360 spawns/sec), and `RexTerminalPaneSource` read-only fallback on non-tmux Rex sessions. | Ph4 |
| TP-15 | LinearMoveStateBlockTests: proves idempotent state transition, unknown-state refusal, and `opened`/`LinearClientId` wire parity. | Ph5 |
| TP-16 | BoardSettleTrustBoundaryTests: proves owner-activated board-bound workflow settles merged card cleanly while any session-authored or unbound draft workflow fails with `SND-AUTH-002`. | Ph5 |
| TP-17 | MetaGateRunBridgeTests: proves delegation to `aw-meta` stub when team config exists and clean pass-through on non-meta repos. | Ph5 |
| TP-18 | BoardWorkflowTemplatesValidationTests: runs `sindri wf validate --skills` over all 7 YAML files asserting 0 `GRAPH-CYCLE-001`, 0 `GRAPH-TRIGGER-001`, and valid `workflow_call` bindings. | Ph6 |
| TP-19 | PrBabysitterAllowlistAndHandsOffTests: proves comments from GitHub logins outside `boards.babysitter.allowedReviewers` are ignored and `hands_off = true` cards skip automation cleanly. | Ph6 |
| TP-20 | TriageAnswerTrustBoundaryTests: proves session-authored workflow attempting `triage_answer` fails with `SND-AUTH-002`, while owner-activated `inbox-triage` answers low-risk rows and holds high-risk rows. | Ph7 |
| TP-21 | ReservedMemoryAuthTests: proves session callers get `SND-AUTH-002` on create, write, AND forget for both `standing-instructions` and `router-corrections`. | Ph7 |
| TP-22 | TriageReopenAndMetaBridgeTests: proves `Reopen` succeeds on `held`, returns `SND-TRIAGE-002` on `settled`, and projects `aw-meta` `owner_questions` cleanly. | Ph7 |
| TP-23 | MateSandboxIsolationTests: proves a process inside Mate's sandbox cannot connect to `SindriPort` directly, cannot invoke any mutating MCP tool or REST endpoint even if it strips headers, and can call only allowlisted RO tools via the forwarder. | Ph8 |
| TP-24 | MateDrawerTopBarAndInsetTests: verifies 9-tab `TopBar` + Mate toggle at `1000 px / 1.3×` (`Stale`/`Sending`), `ReservePage()` inset, `⌘⇧M` toggle, and `< 1600 px` exclusion with `CardDetailSheet`. | Ph8 |
| TP-25 | SelfHealAllowlistAndCooldownTests: proves only the 3 allowlisted Tier-1 verbs execute, `sindri restart`/`mcp register` are refused, 5-min lockfile prevents thrashing, and depth guard halts recursion. | Ph9 |
| TP-26 | SelfHealTier2DraftAndExclusionTests: proves secrets are scrubbed by `Aw.Redaction`, no network/GitHub call is made, and policy refusals (`SND-AUTH-002`, `SND-QUOTA-001`, etc.) write zero drafts. | Ph9 |
| TP-27 | SindriNudgeAndProviderInstallTests: passes updated `sindri-nudge.test.sh:40,70` and verifies `AW_PROVIDER_ANTIGRAVITY=1` + `AW_SINDRI_DISABLE=1`. | Ph9 |
| TP-28 | BillingQuotaGovernorConcurrencyTests: proves 6 parallel panes cannot race past `dailyCapUsd`, corrupt `UsageReadCache` fails closed (`QuotaUnknown`), Stage 1 -> Stage 2 -> Stage 3 strict ordering holds, and subagents inherit `(runId, maxGrantUsd, expiresAt)` without bypass. | Ph10 |
| TP-29 | TierRouterSecurityAndStickinessTests: proves prompt-injected `@tier:t0` inside PR/workflow text is ignored, mutating risk floor always wins over `@tier:t0`, warm-cache stickiness avoids thrashing, and `telemetry.db` never writes raw prompts or bloats `ledger.db`. | Ph10 |
| TP-30 | QuotaAndRouterUiTests: verifies all 5 `QuotaBadge` states, non-focus-stealing `ExtraUsageDecisionSheet`, `router.enabled=false` hide rule, and `>= 15%` regression strip at `1.3x` zoom. | Ph10 |
| TP-31 | GatewayIsolationAndSecurityTests: proves cross-repo and Mate tokens are refused (`SND-AUTH-002`), repo-sourced MCP configs are ignored, stdio upstreams receive zero host secrets, `<server>__<tool>` collisions cannot occur, and foreign `Origin` returns `SND-API-008`. | Ph11 |
| TP-32 | PolicyCompilerSafetyTests: proves `OwnerCaller.Refusal`, symlink rejection, Codex `trust_level` untouched, and explicit Antigravity advisory warning. | Ph11 |
| TP-33 | SymmetricMemorySyncLoopFreeTests: proves ingesting from all 4 harnesses (Claude, Codex, Cursor, Antigravity) deduplicates papercuts into `IMemoryStore`, projects managed blocks back to all 4, and re-running ingest 3x produces zero duplicate facts or sync loops. | Ph11 |
| TP-34 | LiveWallKeyboardAndSlotStabilityTests: verifies `G L` (without breaking `G U` Setup), `⌘1`–`⌘9` + `BringIntoView()`, stable slot order under live waiting state changes (no keystroke misrouting), `⌘⌥←`/`⌘⌥→`, `⌘⇧Z`, `F6`/`⇧F6`, max 6 live WebSockets, and `340 px @ 1.3×` zero-clipping header. | Ph12 |
| TP-35 | LiveWallDualSourceAndSanitizationTests: proves both `TmuxTerminalPaneSource` (including `aw-meta` `-L <team>`) and `RexTerminalPaneSource` render cleanly, unattached sessions show preview + `Open in Rex`, and bidi/ANSI sequences in branch/issue titles are stripped. | Ph12 |
| TP-36 | SyncRexWallServiceTests: verifies `aw-meta`-style `rex new` + iterative `rex split` computed ratios, regex rejection of injected flags, `rex version` probe, and `SND-BOARD-005`/`SND-BOARD-006` error mapping. | Ph12 |
| TP-37 | RemoteAuthAndTailscaleGuardTests: proves `Aw.Sindri.Host` stays bound strictly to `127.0.0.1`, spoofed `Tailscale-User-Login` without valid device token returns `401 SND-REMOTE-001`, expired/reused QR pair code returns `403 SND-REMOTE-002`, and revoked device token is rejected immediately. | Ph13 |
| TP-38 | PairedDeviceLifecycleTests: verifies `sindri remote pair` -> exchange -> authenticated Board/NeedsYou/Wall calls -> `sindri remote revoke` -> immediate denial across `0025_paired_devices.sql`. | Ph13 |
| TP-39 | RemotePwaAndIosViewModelContractTests: verifies mobile shell navigation (`Boards`, `Needs You`, `Live Wall`, `Mate`, `Quota`), extra-usage approval flow, and `rex://` handoff URL validation. | Ph13 |
| TP-40 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph14 |
| TP-41 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph15 |
