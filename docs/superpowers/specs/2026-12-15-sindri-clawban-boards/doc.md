---
aw-doc: 1
id: sindri-clawban-boards-tdd
kind: tdd
title: "Sindri Clawban Boards, Harness Runtime, 4-Harness Memory Sync, Worktree Anti-Sprawl, Open-PR Radar, Meta & Always-On Remote"
status: draft
generated: write_packet.py
source-sha256: f5b2b1d11d4a55b2052c661e2e4382d6d832a6e265026269e6786146dbee81de
repos: [jthorare/agentic-workflow]
---

# Sindri Clawban Boards, Harness Runtime, 4-Harness Memory Sync, Worktree Anti-Sprawl, Open-PR Radar, Meta & Always-On Remote

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Locked owner decisions (D1&ndash;D14) and open questions

See [tdd.html#decisions](tdd.html#decisions).

## Architecture, TLC-verified concurrency invariants, and data flow

See [tdd.html#architecture](tdd.html#architecture).

## Schema (views.db 0018–0019 · context.db 0038 · ledger.db 0026–0027 · telemetry.db)

See [tdd.html#schema](tdd.html#schema).

## UI beautification, 9-tab TopBar budget, Wall mode, Memory, Worktrees & Remote/iOS state contract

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

### Ph2 Add sandbox-hardened CloveWorktrees, centralized sindri worktree manager (D13), and 6 ship-loop block.yaml manifests

### Ph3 Board, Worktree & Open-PR Radar ledger, views.db 0018, context.db 0038, MetaDbReader, wired sindri linear, and 4-harness Rex attribution

### Ph4 Clawban WCAG AA Avalonia theme, Work Board Hub with Open-PR Radar, PageId.Worktrees, Linear editors, and EmbeddedTerminalPane

### Ph5 Add host-composed linear_move_state, board_settle, and aw-meta gate bridge blocks

### Ph6 Ship 7 valid DAG board lifecycle templates (idea-to-pr, unrolled bug-to-pr, split pr-babysitter, pr-auto-settle)

### Ph7 Add host-composed triage_answer, Core reserved-memory guard, views.db 0019, and OwnerCaller aw-meta owner queue bridge

### Ph8 Add sandbox-isolated Centralized Mate (snd-mate) with Host.Auth secret verification, MateForwarderPort, fenced Meta/PR radar, and Cmd+Shift+M drawer

### Ph9 Wire 4-harness Sindri scaffolding, generalized worktree anti-sprawl hook (D13), and safe 2-tier self-healing

### Ph10 Add Loopback LLM Proxy (4-Harness Matrix), ::up/::wrong + PreToolUse Router, 60s-Heartbeat Billing Governor, telemetry.db, and Safe-First UI

### Ph11 Add Tokenized MCP Gateway (+ Human-auth stdio shim), Policy Compiler, and ledger.db 0026 Trust-Scoped 4-Harness Memory Compiler

### Ph12 Add Keyboard-First Multi-Pane Live Wall (G L, Cmd+Shift+[/], Cmd+Shift+Enter) and Direct Horizontal Rex Wall Sync

### Ph13 Add launchd daemon installer, dedicated sandbox-closed RemotePort Tailnet Serve, ledger.db 0027, and /app PWA

### Ph14 Add ShellView single-view refactor and Native Sindri iOS App (Aw.Sindri.Ui.iOS) in isolated macOS solution

### Ph15 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph16 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When a workflow graph contains a run_skill node referencing a loaded skills/<name>/block.yaml block, the workflow engine shall enforce per-`(workflow, revision, specHash, repo, skillFolderSha)` owner push approval across all start/rerun/call paths, fence dynamic inputs, bound timeout &le; 48h, and route edges by mapped outcome.
- **REQ-2** While a run_skill session writes a non-empty waiting field to AW_RESULT_FILE, the workflow engine shall redact the text, project it into view_needs_you, skip the 120 s idle sweep, and keep the session joinable via EmbeddedTerminalPane or Rex.
- **REQ-3** Where a repo opts into worktrees.strategy: clove, Infrastructure shall probe IsStandaloneClone and VerifiedCloveParentDir without System.IO in Core, emit <clone> RW before non-optional RO <clone>/.git overlay + rename deny (passing git-meta-ro), commit via hardened host git_commit (-F -, no ~/.gitconfig, no --amend), and refuse dirty removal with SND-WT-004.
- **REQ-4** When any agent across Claude Code, Codex, Cursor, or Antigravity runs in a Sindri-profiled repo, config/hooks/block-worktree-add.sh (under 500 ms, honoring AW_SINDRI_DISABLE=1) and Claude's EnterWorktree guard shall redirect raw git worktree add and unmanaged clove new to sindri worktree create / worktree_create (reusing $AW_WORKTREE_ROOT validated by SandboxFactProbe), enforce tracked-only MCP worktree_release & ownership parity, mount PageId.Worktrees via WorktreesLink, and sweep only clean merged/closed worktrees (never forced, SND-WT-004).
- **REQ-5** When existing IContextEngine.OpenPulls (GitHubRecordFeeds, removed_at IS NULL AND blocked = 0) syncs open or draft PRs across profiled repos, read-side OpenPrBoardComposer (lossless across views rebuild) joined with cached IReviewSummaries/GitHubPullStates (CI unknown fallback) shall attach live status to linked cards, materialize unlinked open PRs as non-draggable PR-only cards, surface neglected PRs (Ready to merge, Review waiting, CI failing, Conflicts, Stale > 24h, excluding hands_off & parked drafts) in Board, FencePlan.BoardPrRadar Mate, and iOS/PWA, and emit same-repo/explicit-binding board.pr.closed to sweep clean worktrees.
- **REQ-6** When the owner opens Sindri, the app shall preserve all 9 top-level TopBar tabs (1000 px / 1.3x via TopBar.axaml.cs) and existing PageId.Memory (G M) while hosting Board | List | Wall (V, G B, G L; keeping G U on Setup) inside Work with ShellWindow fixed-page support.
- **REQ-7** When the owner edits a Linear project, posts a status update, edits an issue, or replies to a comment thread via wired sindri linear or UI, the control plane shall enforce OwnerCaller.Refusal, apply the write to context.db Store/Migrations/0038 with opened/LinearClientId and SND-LINEAR-409, and leave sindri project edit untouched.
- **REQ-8** While any Claude Code, Codex, Cursor, or Antigravity session or aw-meta lane runs in Rex or binds via self-only agent_bind, Sindri shall capture REX_BLOCK/AW_META_* via default-on fleet-state.sh, read meta.db via Infrastructure/Meta/MetaDbReader (declared in deps.yaml), and provide strict regex-validated Open in Rex degrading to >_ Peek on SND-BOARD-005.
- **REQ-9** When the owner enables Hands-off on a card, Sindri shall acquire ICardAutomationGate, cancel active automated runs on that card, and refuse workflow triggers, linear_move_state, and MCP mutations with SND-BOARD-003.
- **REQ-10** Where a board has auto_move enabled and a card is not Hands-off, valid DAG templates shall transition Linear states via linear_move_state, delegate local repo gates to meta_gate_run when configured, and settle strictly via owner-activated board_settle.
- **REQ-11** When a workflow or aw-meta team raises a low-risk ask_owner question, owner-activated inbox-triage shall settle via triage_answer against owner-only standing-instructions, restrict Reopen to held rows (SND-TRIAGE-002 on settled), and enforce SND-TRIAGE-001 on all high-risk and skill waiting rows.
- **REQ-12** When the owner toggles ⌘⇧M, Sindri shall open one persistent Centralized Mate drawer whose sandbox closes SindriPort (routing macOS control.json and Linux sindri.sock exclusively to MateForwarderPort), verified in Host.Auth before UseMcpCaller with allowlist enforced before McpToolTable.cs:41 ToolkitTools.
- **REQ-13** When any agent hits a degraded Sindri state (unless AW_SINDRI_DISABLE=1), its scaffolding shall run only the 3 allowlisted Tier-1 commands under a 5-min lockfile + depth guard, or write an Aw.Redaction-scrubbed local Tier-2 draft (excluding expected policy refusals).
- **REQ-14** When prompts run through Sindri's Harness Runtime, full proxy enforcement shall protect Claude Code + API-key runs (with per-session bearer, allowlisted inference paths, closed direct EgressProxy bypass, fail-open wrapper, and aw-headroom.sh coordination) while Cursor/Antigravity/OAuth Codex run in honest advisory mode, using human-only ::up/::wrong/::tier below Step-5 risk floor, TLC-verified 2-phase ReserveQuotaSlot, safe-first ExtraUsageDecisionSheet, and rotating telemetry.db.
- **REQ-15** When papercut memories or rules are ingested across Claude, Codex, Cursor, and Antigravity (using real macOS paths and deterministic offline (Scope, ContentHash) dedupe), Sindri shall project ONLY TrustLevel.OwnerAuthored facts into global + .git/info/exclude-local files (never dirtying git-tracked symlinks), keep imported/agent facts fenced in memory_search, and host curation inside existing PageId.Memory (G M).
- **REQ-16** When the owner opens Work &rarr; Wall (G L) or runs sindri board wall, Sindri shall render 2–6+ dual-source tmux (capture-pane -e -p) / Rex (rex capture/rex send) columns (server-capped at 6 live WS, per-pane paste buffers, bidi-sanitized headers with non-collapsible quota alert) with pinned ⌘1–⌘9 + BringIntoView(), ⌘⇧[/⌘⇧] (macOS) / Ctrl+Alt+PageUp/Down (Linux/Win), ⌘⇧Enter zoom, ⌘⇧L/F6 escape (preserving ⌘⌥←/→ RegionStep), and direct horizontal rex split --split=right --ratio round(100*remaining/(remaining+1)) tiling.
- **REQ-17** When the owner enables sindri serve install-daemon + sindri remote on and pairs via &ge; 128-bit CSPRNG QR/manual code, Sindri shall serve sandbox-closed RemotePort over Tailscale Serve --https=8443 (Funnel off, ledger.db 0027, scoped CallerClass.RemoteHuman, default-TLC-verified atomic pair & register-before-recheck immediate device_id WS teardown) powering zero-Node /app PWA (HttpOnly cookie) and isolated native Aw.Sindri.Ui.iOS (ios/AgenticWorkflow.iOS.slnx, &ge; 44 pt targets, single-tap Wall selector).

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | RunSkillBlockValidationTests: rejects unknown skill ids (with kebab-case hint), missing required inputs, missing/`> 48h` `timeout`, and unmapped edge outcome labels; passes `GraphBlockFenceTests` and in-process `sindri wf validate --skills`. | Ph1 |
| TP-2 | RunSkillExecutionForEachAndTestModeTests: proves outcome branching, `for_each` body execution, output interpolation, and fenced `sindri wf test` (without `--with-agents`). | Ph1 |
| TP-3 | RunSkillWaitingNeedsYouAndIdleTests: proves `waiting` text is redacted, projected into `view_needs_you`, and skipped by `IdleSessions` past 120 s. | Ph1 |
| TP-4 | RunSkillD7ParityAndSecurityTests: proves `RunWorkflowService`, `RerunWorkflowRunService`, `RunWorkflowBlock`, and `GraphAgentLoop` all enforce whole-folder SHA push approval, reject draft revisions for sessions (`SND-AUTH-002`), strip `github` egress on `pushes: false`, fence dynamic inputs, and reject host paths outside `$AW_DIR`/worktree/run dir. | Ph1 |
| TP-5 | CloveAndWorktreeSandboxTests: proves `Core` has zero `System.IO`, `PlanChecks` accepts verified `.clove/` AND `$AW_WORKTREE_ROOT/<repo>/` (refusing arbitrary paths `SND-LAUNCH-015`), `git-meta-ro` blocks writes + `.git` rename, and host `git_commit` rejects `--amend`/symlinks/filters/`~/.gitconfig`. | Ph2 |
| TP-6 | CentralizedWorktreeSecurityAndAntiSprawlTests: proves branch flag-injection (`-b`/`..`) and path traversal are rejected, MCP `worktree_release` rejects raw paths/live sessions/foreign owners/sandboxed Steps, offline `create` succeeds without deadlock, `.claude/worktrees/` orphans are listed, and dirty/unpushed trees return `SND-WT-004`. | Ph2 |
| TP-7 | ShipLoopBlockManifestTests: validates all 6 new `block.yaml` files via `sindri wf validate --skills`. | Ph2 |
| TP-8 | BoardWorktreeAndOpenPrRadarTests: passes `ViewStoreContract` against SQLite `0018` + `InMemoryViewRows`, proves unlinked open PRs materialize as `PR-only` cards with `ready_merge`/`stale_idle`/`ci_failing_idle` radar badges, and proves PR merge triggers non-forced worktree sweep. | Ph3 |
| TP-9 | MetaDbReaderAndDepsTests: passes `Aw.Architecture.Tests` (`DEPS-EDGE-001`, `DEPS-STALE-001`, `ARCH-DIR-005`) and reads both named and legacy `meta.db` while rejecting invalid `team`/`prNumber`. | Ph3 |
| TP-10 | LinearWriteAndFocusRexSecurityTests: proves wired `sindri linear` leaves `sindri project edit` intact, and proves `FocusRexSession` rejects `-S`, `-C`, `-e`, and `..`. | Ph3 |
| TP-11 | BoardRadarAndWorktreesPageA11yTests: verifies 9-tab `TopBar` at `1000 px / 1.3x`, D14 `PRs left behind` filter & `PR-only` card actions, `PageId.Worktrees` inline dry-run confirm (`Confirm`/`Keep`/`Esc`), `Sweeping…`, `64/64` cap, `SND-WT-004`/`SND-AUTH-002`, Border-wrapped a11y, and polite sweep announcement. | Ph4 |
| TP-12 | EmbeddedTerminalPaneDualSourceTests: proves per-pane `"sindri-paste-<hash>"` isolation, adaptive `capture-pane -e -p` throttling (0 Hz off-screen), `⌘⇧L` escape, and `RexTerminalPaneSource` `rex capture`/`rex send` + ownership check. | Ph4 |
| TP-13 | LinearMoveStateBlockTests: proves idempotent state transition, unknown-state refusal, and `opened`/`LinearClientId` wire parity. | Ph5 |
| TP-14 | BoardSettleTrustBoundaryTests: proves owner-activated board-bound workflow settles merged card cleanly while any session-authored or unbound draft workflow fails with `SND-AUTH-002`. | Ph5 |
| TP-15 | MetaGateRunBridgeTests: proves delegation to `aw-meta` stub when team config exists and clean pass-through on non-meta repos. | Ph5 |
| TP-16 | BoardWorkflowTemplatesValidationTests: runs `sindri wf validate --skills` over all 7 YAML files asserting 0 `GRAPH-CYCLE-001`, 0 `GRAPH-TRIGGER-001`, and valid `workflow_call` bindings. | Ph6 |
| TP-17 | PrBabysitterAllowlistAndHandsOffTests: proves comments from GitHub logins outside `boards.babysitter.allowedReviewers` are ignored and `hands_off = true` cards skip automation cleanly. | Ph6 |
| TP-18 | TriageAnswerTrustBoundaryTests: proves session-authored workflow attempting `triage_answer` fails with `SND-AUTH-002`, while owner-activated `inbox-triage` answers low-risk rows and holds high-risk rows. | Ph7 |
| TP-19 | ReservedMemoryAuthAndArchTests: passes `Aw.Architecture.Tests` (`ARCH-SLICE-001`) and proves session callers get `SND-AUTH-002` on create, write, AND forget for both `standing-instructions` and `router-corrections`. | Ph7 |
| TP-20 | TriageReopenAndMetaBridgeTests: proves `Reopen` succeeds on `held`, returns `SND-TRIAGE-002` on `settled`, and proves `owner-answer` enforces `OwnerCaller.Refusal` & `FencePlan`. | Ph7 |
| TP-21 | MateForwarderFenceAndMiddlewareTests: proves `Host.Auth` runs before `UseMcpCaller`, `McpSurfaceTests` passes, Mate cannot reach `SindriPort` on macOS or Linux, `ToolkitTools` is blocked before dispatch, and `meta_status`/`board_pr_radar` output is fenced. | Ph8 |
| TP-22 | MateDrawerTopBarAndInsetTests: verifies 9-tab `TopBar` + Mate toggle at `1000 px / 1.3×`, `ReservePage()` inset, `⌘⇧M`, and `< 1600 px` exclusion. | Ph8 |
| TP-23 | WorktreeAntiSprawlHookTests: passes extended `block-worktree-add.test.sh` & `antigravity-adapter.test.sh` proving `< 500 ms` execution, profiled-repo deny on `git worktree add`/`clove new`/`EnterWorktree`, non-profiled clove repo allow on `clove new`, `AW_SINDRI_DISABLE=1` fallback, and hook-env-only `AW_ALLOW_RAW_WORKTREE=1`. | Ph9 |
| TP-24 | SelfHealAllowlistAndTier2ExclusionTests: proves strict 3-command Tier-1 allowlist, 5-min lockfile, depth guard, `Aw.Redaction` scrubbing, and zero drafts on policy refusals. | Ph9 |
| TP-25 | SindriNudgeAndProviderInstallTests: passes `sindri-nudge.test.sh:40,70` and verifies `install-clove.sh` precedence & `AW_PROVIDER_ANTIGRAVITY=1`. | Ph9 |
| TP-26 | ProxySecurityHeadroomAndHeartbeatTests: proves `AW_SINDRI_PROXY_TOKEN` passes via `secretsFd` (absent from `sandbox-plan.json`) and is stripped before `upstreamChain`, non-inference paths/redirects fail, direct `CONNECT` is blocked, and >5 min slow stream aborts upstream BEFORE TTL reclaim (never overshooting `dailyCapUsd`). | Ph10 |
| TP-27 | TierRouterPreToolUseAndHmacTelemetryTests: proves `::tier t0` cannot override mutating risk floor, tool-time `PreToolUse` escalates deferred mutating ops to `T3`, and `telemetry.db` stores 256-bit HMAC `prompt_hash` + emits audit events. | Ph10 |
| TP-28 | SafeFirstQuotaAndRouterUiTests: verifies safe-first `ExtraUsageDecisionSheet` (no `A` spend hotkey, Stage-3 polite live announcement, popover `Esc` focus return), all 6 `QuotaBadge` states, and `1000 px / 1.3×` wrap budget. | Ph10 |
| TP-29 | GatewayTokenStdioAuthAndSsrfTests: proves missing bearer returns 401, `POST /sindri/gateway/tokens` requires `CallerClass.Human` + canonical profiled `PWD`, cross-repo/Mate tokens fail, and HTTP/SSE upstreams strip inbound bearers & block SSRF/redirects. | Ph11 |
| TP-30 | MemoryMigration0026TrustAndOfflineDedupeTests: proves `0026_memory_provenance.sql` applies cleanly, untrusted repo/agent facts NEVER project until `promote`, marker breakout is escaped, offline Ollama-less ingest produces 0 duplicates across 3x runs, and `git status` stays clean. | Ph11 |
| TP-31 | MemoryPageAndPolicyCompilerUiTests: verifies `PageId.Memory` (`G M`) diff preview, partial `3/4` sync/cap/`SND-AUTH-002` states, post-archive focus return, and `PolicyCompiler` symlink/Codex guards. | Ph11 |
| TP-32 | LiveWallKeybindNonCollisionAndSlotTests: proves `G L`, `⌘⇧[`/`⌘⇧]`, `⌘⇧Enter` (with unzoom focus return), `⌘⇧L`, and `⌘1`–`⌘9` + `BringIntoView()` work without colliding with `G U`, `⌘⌥←`/`⌘⌥→` (`ShellWindowTests`), or `⌘⇧Z`, and pinned slots never reorder live. | Ph12 |
| TP-33 | LiveWallHeaderStatesAndWsCapTests: verifies `▲ Extra-usage` stays visible at `340 px @ 1.3×`, `TakenOver`/`Gone`/`Reconnecting`/filter-empty states render, bidi/ANSI is stripped, and server enforces max 6 live WS streams. | Ph12 |
| TP-34 | DirectHorizontalRexWallSyncTests: proves `round(100 * remaining / (remaining + 1))` produces `75, 67, 50` for 4 equal columns, `--rebuild`, partial-sync `SND-BOARD-006`, `(actor, target, code)` audit events, and rejection of `-S`/`-C`/`..`. | Ph12 |
| TP-35 | RemotePortIsolationAndAuthTests: proves sandboxed procs cannot reach `<RemotePort>`, `SindriPort` guards stay untouched, Funnel-on returns `SND-REMOTE-003`, `CallerClass.RemoteHuman` refuses `remote pair`/`profile`/`policy`/`gateway` (`SND-AUTH-002`), and 3 wrong pair attempts burn the code (`SND-REMOTE-002`). | Ph13 |
| TP-36 | RegisterBeforeRecheckWsRevokeTests: proves concurrent `TerminalSocketEndpoint` connect + `sindri remote revoke` can NEVER leave an active socket open (zero race window) and rejects reconnects (`401 SND-REMOTE-001`). | Ph13 |
| TP-37 | RemotePwaQrAndCellularTimeoutTests: verifies `QrMatrixEncoder`, `/app/pair` `HttpOnly; Secure; SameSite=Strict` cookie + exact `Origin` + `X-Sindri-Remote: 1`, `375 px` layout, white QR quiet-zone + manual fallback, and configurable `ConnectTimeout`. | Ph13 |
| TP-38 | ShellViewLifetimeAndLinuxCiParityTests: verifies desktop `Aw.Sindri.Ui.Tests`, `Aw.Architecture.Tests`, and `check-deps.mjs` stay 100% green on `ubuntu-24.04` with zero iOS workload installed. | Ph14 |
| TP-39 | IosViewModelAndRexUrlSecurityTests: verifies `MobileShellView` ViewModels (including D14 Open-PR Radar), single-tap Wall selector, safe-first extra-usage approval, FaceID-lockout/Tailnet-off/revoked recovery states, and strict `rex://` allowlist + uninstalled fallback. | Ph14 |
| TP-40 | IosMacBuildWorkflowCheck: macOS CI job builds `ios/AgenticWorkflow.iOS.slnx` for iOS simulator (`net10.0-ios`) with zero warnings. | Ph14 |
| TP-41 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph15 |
| TP-42 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph16 |
