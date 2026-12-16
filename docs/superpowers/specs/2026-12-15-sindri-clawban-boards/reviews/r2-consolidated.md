# Consolidated Plan Review — sindri-clawban-boards-r2

**Plan:** `plans/sindri-clawban-boards-r2/plan.md`
**Reviewed:** 2026-12-16
**Lenses applied:** product · arch · design · devex · security

## Round 1 Closure

Every Round 1 CRITICAL architectural, DevEx, and product defect (`clove` flags, TLC `hands_off`/`settled` reopen, DAG-unrolled `bug-to-pr` & single-trigger `pr-babysitter-*`, 6 `SKILL.md` Result blocks + 12 evals, Host-composed `linear_move_state`, `AnswerQuestionService` `SND-TRIAGE-001`, owner-only `standing-instructions`, `SkillSeed` fencing, `EmbeddedTerminalPane`, WCAG AA tokens) was closed cleanly. Architecture improved from `REDESIGN` (`BLOCKED`) to `NEEDS_WORK` (0 CRITICALs); Design improved from `BLOCKED` (2/5 A11y) to `NEEDS_WORK` (4/5 A11y). Remaining Round 2 blockers stem from two partially closed Round 1 security seams (`snd-mate` server-side MCP allowlist, `clove` standalone `.git` mount) plus concrete codebase gaps in the newly added D5 (Linear project/comment writes), D6 (`REX_BLOCK` + `rex` focus), and D7 (PR 9 self-healing).

## Normalized findings

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R2-01 | CRITICAL | security | PR 8 (`McpToolTable.cs:19-102`, `McpEndpoint.cs:64-79`, `PlanChecks.cs:42-45`) | `snd-mate` MCP allowlist is client-side only; `/sindri/mcp` serves all ~50 mutating tools and strips `X-Sindri-Launch-Secret`; `PlanChecks.IsGitDirectory` blocks repo-less `$AW_SINDRI_HOME/mate/`. | Enforce Mate's read-only allowlist server-side in `McpToolTable` keyed by cryptographically verified Mate launch secret (dedicated `/sindri/mate/mcp` or secret-verified session) and add repo-less `Mate` sandbox plan mode in `PlanChecks`. |
| R2-02 | CRITICAL | security | PR 2 (`CloveWorktrees`, `PlanChecks.cs`, `BubblewrapArgv.cs:60`, `SandboxCanaries.cs`) | Standalone `<clone>/.git/` RO mount breaks `git add`/`commit` (`index.lock`) unless `GIT_INDEX_FILE` is relocated, `--ro-bind-try` skips missing `.git/hooks`, and existing `hooks-run`/`git-ref` canaries do not test `.git/hooks` or `.git/config`. | Mount `<clone>/.git` non-optional RO + `GIT_INDEX_FILE=<runArea>/git-index` + minimal writable `objects`/`refs/heads/<ns>`/`logs/refs/heads/<ns>`, add real `git-meta-ro` canary, and pass `-c core.hooksPath=/dev/null -c core.fsmonitor= -c core.sshCommand=false` on host `git` calls. |
| R2-03 | CRITICAL | security · devex · product · arch | PR 9 (`CommandTable.cs:95`, `RestartProcessService.cs:23`, `RegisterMcpService.cs:22`, `sindri-nudge.sh:40`) | Tier-1 self-heal calls non-existent `sindri serve --headless`, `OwnerCaller`-refused `sindri restart --wait`, and Codex-auto-trusting `sindri mcp register --apply` (missing Antigravity); `sindri-nudge.sh:40` swallows exit 1; Tier-2 autonomously posts logs to public GitHub and spawns `/bugFixOrchestrator` (exfiltration + recursion + issue-spam risk). | Lock Tier 1 strictly to `sindri --headless` (when down), `sindri views rebuild`, and `sindri repo onboard` (only for profiled repos) with `$AW_STATE_DIR/self-heal.lock` 5-min cooldown + `AW_SINDRI_SELF_HEAL_DEPTH=1`; make Tier 2 write only a deterministic `Aw.Redaction`-scrubbed local draft (`$AW_SINDRI_HOME/self-heal/reports/<hash>.md`) for owner review (`CallerClass.Human`); fix `sindri-nudge.sh` exit handling + static status codes. |
| R2-04 | CRITICAL | devex · product · arch · security | PR 3, PR 9 (`fleet-state.sh:19-24,74-83`, `install-fleet.sh:22`, `FleetStateFiles.cs:126`, `EnvironmentAllowlist.cs`, `fleet-state.test.sh:20`) | `REX_BLOCK` regex applied to `TERM_PROGRAM` drops `TERM_PROGRAM`; `fleet-state.sh` drops `antigravity`, `install-fleet.sh` skips Codex/Cursor, `setup.sh` makes fleet opt-in; C# `FleetStateFiles` discards `Env`; `agent_bind` permits cross-session spoofing/arbitrary `rexBlock`; `focus-rex` lacks `OwnerCaller.Refusal` and exact `rex 1.0.2` flags. | Separate regexes for `REX_BLOCK` & `TERM_PROGRAM`; support all 4 harnesses (`claude`, `codex`, `cursor`, `antigravity`) and make `install-fleet.sh` default-on in `setup.sh`; preserve `Env` in `FleetStateFiles.cs` + `EnvironmentAllowlist.cs`; restrict `agent_bind` to self-binding without caller-supplied `rexBlock`; require `OwnerCaller.Refusal` on `focus-rex` and use `--autostart=false --timeout 3s` + `.block.window_id` + `.info.kind=="app"` + `rex block focus` + `open -a Rex` with `>_ Peek` fallback. |
| R2-05 | HIGH | arch | PR 7 (`GraphBlockRegistry.cs`, `LedgerQuestionPort.cs`, `CreateMemoryService`) | `inbox-triage` has no `IGraphBlock` able to settle as `service:workflow:inbox-triage`, `LedgerQuestionPort.Post` races `GraphWorkflow.Ask` parking, and `CreateMemoryService` does not reserve `standing-instructions`. | Add Host-composed `triage_answer` `IGraphBlock` (`GraphTestBindings.Bound`, `ReadOnly = false`), dispatch `inbox-triage` post-park with backoff on `SND-GRAPH-NOT-WAITING`, and reserve `standing-instructions` in `CreateMemoryService`. |
| R2-06 | HIGH | arch | PR 3, PR 7 (`SqliteViewStore.cs:50-76`, `ViewSql.cs:60-62`, `0018/0019` migrations) | SQL `CHECK` constraints on `view_*` abort whole `PageRows.Finish()` pages instead of stalling per event; snake_case virtual column names fail `ViewSql.ToLowerInvariant()`; `prRefs[]` JSON array cannot be indexed by a virtual column. | Enforce invariants in `CommandGate`/event validators (no SQL `CHECK` on `view_*`), use lowercase single-word virtual column names registered across `ViewNames.All`/`ViewSql._tables`/`ViewColumns.JsonPath` + tests, and use `primarypr` virtual column + JSON scan (or link rows) for PR lookups. |
| R2-07 | HIGH | arch · security · design | PR 3, PR 4 (`0032_s1l_linear_hub.sql`, `LinearWriteClient.cs:125`, `ContextLinearWriteGate.cs:10`, `ProjectAddView.axaml`, `LinearIssueSheetView.axaml`) | `linear_comment` has no `parent_id`, `LinearWriteClient` is hardcoded to `LinearIssueView` with no project/update write-through; `ContextLinearWriteGate` allows sessions; `ProjectAddView`/`ProjectSheetView`/`LinearIssueSheetView` lack full create/health/update/threaded-reply/409/discard UX. | Add `context.db` migration `0036` (`linear_comment.parent_id` + `linear_project_update`), generalize `LinearWriteClient.Send<TData, TResult>`, enforce explicit `OwnerCaller.Refusal` + picked-team + `parentCommentId` ownership + `FencePlan`/D10 author filter, and share complete project/comment UI controls across `ProjectAddView`, `ProjectSheetView`, `CardDetailSheet`, and `LinearIssueSheetView`. |
| R2-08 | HIGH | design · product | PR 4, PR 8 (`ShellViewModel.cs:110-121`, `TopBar.Counts.cs:47`, `board-mockup.png`) | Adding a 10th `Boards` tab + Mate button overflows `TopBar` at `1000 px / 1.3x` by ~126 px; 215 px sidebar + 4–5 columns + 350 px Mate drawer squishes columns to ~125–160 px at `1280x800`; missing `SND-BOARD-005` fallback UX and roving card focus; mockup puts `[Self-heal]` inside read-only Mate terminal. | Keep 9 top-level tabs intact (`Work` owns `Board | List | Wall` via `V` + `G B`/`G U` chords + collapsible sidebar, keeping `"Search…"` short); give columns `MinWidth = 260 px` in horizontal `ScrollViewer`, auto-collapse sidebar below `1200 px`, keep `CardDetailSheet`/`MateDrawer` mutually exclusive below `1600 px`, define `SND-BOARD-005` -> `>_ Peek` fallback, add roving card focus, and surface self-heal notices via `ToastHost`/`HealthPage`. |
| R2-09 | HIGH | security | PR 1, PR 6 (`RerunWorkflowRunService.cs:23-81`, `RunWorkflowBlock`) | `workflow_rerun` and `run_workflow` bypass PR 1's D7 `pushes: true`, active-revision, and `hands_off` guards. | Inject `ICallerContextAccessor` into `RerunWorkflowRunService` and enforce D7 push-approval, active-revision, and `hands_off` checks in both `RerunWorkflowRunService` and `RunWorkflowBlock`, re-verifying inside `GraphAgentLoop`. |
| R2-10 | HIGH | devex | PR 3, PR 6, PR 9 (`GraphBlockRegistry.cs`, `providers/lib.sh:258`, `CommandTable.cs:92`, `ProjectVerbs.cs`) | `pr-auto-settle.json` references non-existent `close_item`/`remove_worktree` blocks; `sync-rules.sh` only syncs repo rules (global rules use `providers/lib.sh:258`); `sindri linear` vs `ProjectVerbs.cs` CLI conflict & missing catalog rows (`SessionBindingRows`, `LinearProjectRows`). | Add Host-composed `board_settle` `IGraphBlock` (+ `docs/workflows/blocks/board_settle.md`); wire PR 9 global rules via `providers/lib.sh:258` (+ Cursor pasteable/.cursor/rules within `voice.test.sh` byte cap); unify Linear project CLI under `sindri project` (no conflicting `sindri linear project` verb), add `SessionBindingRows`/`LinearProjectRows`, and extend `SkillsFlag.cs:23` for `wf validate`. |
| R2-11 | MEDIUM | product · arch · devex | Plan-wide | Cold-start empty `standing-instructions` store; missing M5 ROI metrics; stale counts (`57` `SKILL.md`, `25` blocks); clarify `run_skill` in `for_each` and `CommandGate` lock release before I/O; dead-session pruning & subagent suppression on `view_session_bindings`; add `docs/sindri/SETUP.md` & `memory_search.md`. | Add inline `"Save as standing instruction"` on low-risk `NeedsYou` answers; add M5 self-heal ROI row; update exact counts (`57` skills, `25` blocks); document `for_each` + pre-I/O `CommandGate` release + 24h dead-binding TTL + subagent filter + missing docs. |

## Top tensions (cross-lens)

1. **Autonomous Tier-2 Self-Healing vs. Public Repo Exfiltration & Recursion (Product/D7 vs. Security/Architecture):** D7 wants agents to fix Sindri issues automatically without making the owner babysit Sindri, while Security (`R2-03`) and Architecture (`R2-F5`) prove auto-posting LLM-scrubbed logs to public GitHub risks secret leakage and infinite `/bugFixOrchestrator` recursion. **Resolution:** Keep Tier 1 fully autonomous for the 3 verified safe idempotent commands (`sindri --headless`, `sindri views rebuild`, `sindri repo onboard` for profiled repos) with a 5-min lockfile + depth guard + 1-line owner report; make Tier 2 write a deterministic `Aw.Redaction`-scrubbed local draft under `$AW_SINDRI_HOME/self-heal/reports/` with 1-click owner confirmation to file on GitHub or run `/bugFixOrchestrator`.
2. **Cohesive Boards Hub vs. `TopBar`'s 9-Tab 1000 px Budget (Product D5 vs. Design `D2-01`):** Adding a 10th `Boards` top-bar tab overflows `TopBar.Counts.cs:47` by ~126 px at `1000 px / 1.3x`. **Resolution:** Keep all 9 existing top-bar tabs (`Projects`, `Work`, `Agents` all preserved!) and host the cohesive Boards Hub + `Board | List | Wall` modes on `Work` (with `G B` jumping straight to `Work → Board` and `G U` to `Work → Wall`), reserving the single extra TopBar slot for the icon-foldable Mate toggle.
3. **No tension between Security and Architecture:** Both converged on server-side `McpToolTable` enforcement for `snd-mate`, `GIT_INDEX_FILE` + `git-meta-ro` canary for `clove`, `triage_answer` Host block, and `OwnerCaller.Refusal` on `focus-rex` and Linear project/comment writes.
4. **No tension between DevEx and Product:** Both converged on making `install-fleet.sh` default-on across all 4 harnesses (Claude, Codex, Cursor, Antigravity) and correcting the real `sindri --headless` and `rex` CLI contracts.

## Per-lens highlights

### Product
- Top wins: All 6 Round 1 findings resolved cleanly; D5/D6/D7 add real daily retention value.
- Top gaps: `fleet-state.sh` opt-in & missing Antigravity/Codex/Cursor; Tier-1 CLI/auth mismatches + Tier-2 issue-spam; `standing-instructions` cold-start.
- File: `plans/sindri-clawban-boards-r2/product-review.md`

### Architecture
- Top wins: Zero CRITICALs (`NEEDS_WORK`); R1 TLC concurrency guards, DAG templates, and Host composition all hold.
- Top gaps: Missing `triage_answer` block; `views.db` SQL `CHECK` vs `PageRows.Finish()` & `ViewSql.ToLowerInvariant()`; `context.db` `0036` migration for Linear project updates & `parent_id`; C# `FleetStateFiles` dropping `Env`; Tier-1 CLI/recursion.
- File: `plans/sindri-clawban-boards-r2/arch-review.md`

### Design
- Top wins: Accessibility rose from 2/5 to 4/5; 7/10 Round 1 findings cleanly closed (`D-01`, `D-02`, `D-03`, `D-06`, `D-08`, `D-09`, `D-10`).
- Top gaps: 10th TopBar tab overflow at `1000 px / 1.3x`; 4–5 column width math with sidebar + Mate drawer; missing `ProjectAddView` / shared `LinearIssueSheetView` reply UI; `SND-BOARD-005` fallback UX.
- File: `plans/sindri-clawban-boards-r2/design-review.md`

### Devex
- Top wins: All 3 Round 1 CRITICALs closed (`clove` flags, DAG templates, 6 `SKILL.md` + 12 evals).
- Top gaps: `sindri serve --headless` / `restart` / `sindri-nudge.sh` exit-1 bug; `fleet-state.sh` `TERM_PROGRAM` regex & 3/4 harness install gap; `rex` exact focus sequence; missing `board_settle` block for `pr-auto-settle.json`; `providers/lib.sh` global rule wiring.
- File: `plans/sindri-clawban-boards-r2/devex-review.md`

### Security
- Top wins: `AnswerQuestionService` `SND-TRIAGE-001`, owner-only `standing-instructions`, `SkillSeed` fencing, and Host `linear_move_state` all closed cleanly.
- Top gaps: Server-side `McpToolTable` allowlist for `snd-mate` + repo-less `Mate` sandbox mode; `clove` standalone `.git` RO mount + `GIT_INDEX_FILE` + `git-meta-ro` canary; Tier-2 public GitHub exfiltration guard; `RerunWorkflowRunService` / `RunWorkflowBlock` D7 parity; `agent_bind` self-only & `focus-rex` `OwnerCaller.Refusal`.
- File: `plans/sindri-clawban-boards-r2/security-review.md`

## Recommended next actions

1. **Apply all 11 normalized Round 2 fixes (`R2-01`–`R2-11`) to PR 1–9** — closes every CRITICAL and HIGH across all 5 lenses.
2. **Add Milestone 6 (PR 10 & PR 11) for Owner Decisions D8 & D9** — native MCP Gateway + Event Normalizer + Unified Policy Compiler + `claw-machine` Adaptive Tier Router (T0–T3) + Subscription Allotment vs. Extra-Usage Final-Fallback Billing Governor (PR 10), and Keyboard-First Multi-Pane Live Wall (`Work → Wall`, 2–6+ columns) + Rex Ultrawide Layout Sync (PR 11).
3. **Rebuild the `/system-design` packet (fixing the 6 overflowing deck slides) and run `/autoplan` Round 3** across all 5 lenses.

## Lens status

| Lens | File | Status |
|---|---|---|
| Product | `product-review.md` | ✓ (`RETHINK` -> `BLOCKED`) |
| Architecture | `arch-review.md` | ✓ (`NEEDS_WORK`) |
| Design | `design-review.md` | ✓ (`NEEDS_WORK`) |
| Devex | `devex-review.md` | ✓ (`BLOCKED`) |
| Security | `security-review.md` | ✓ (`BLOCKED`) |

## Overall verdict

Blocked by 4 CRITICAL and 6 HIGH findings (`R2-01` through `R2-10`), concentrated in the newly added D5/D6/D7 surfaces plus two remaining Round 1 security details (`snd-mate` server-side MCP allowlist and `clove` standalone `.git` RO mount).

verdict: BLOCKED
