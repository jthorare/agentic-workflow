# Status — Sindri Clawban Boards, Native Harness Runtime, Memory Sync, Meta Integration & Always-On Remote

- **Slug:** `sindri-clawban-boards`
- **Repo:** `jthorare/agentic-workflow`
- **Umbrella issue:** `#4912` (`https://github.com/jthorare/agentic-workflow/issues/4912`)
- **Design PR:** `#4914` (`https://github.com/jthorare/agentic-workflow/pull/4914`, branch `joithor:docs/sindri-clawban-boards-design`)
- **Child milestone issues:** M1 `#4915` · M2 `#4916` · M3 `#4917` · M4 `#4918` · M5 `#4919` · M6 `#4920` · M7 `#4921`
- **Stage:** Post-Round-3 `/autoplan` complete (3 full 5-lens rounds + TLC formal check); pushed to PR `#4914` and bidirectionally linked across `#4912` and `#4915`–`#4921`.
- **Verified repo counts:** 57 native skills on disk (`25` existing `block.yaml` manifests); `context.db` has 37 migrations (next free: `0038`); `ledger.db` has 24 migrations (next free: `0025`); `views.db` has 17 migrations (next free: `0018`); `TopBar` has 9 tabs (`Home`, `Projects`, `Work`, `Workflows`, `Context`, `Agents`, `System`, `Reviews`, `Connections`); `aw-meta` ships `aw-meta-launch --viewer rex` and `meta.db` (`docs/csharp/meta.md`).

## Owner Decisions (Locked — D1 through D12)

| ID | Date | Decision |
|----|------|----------|
| **D1** | 2026-12-15 | **All 4 original phases in scope:** `run_skill` + `clove`, Board UI + Clawban visual polish, Minion-as-Workflows + Linear auto-move, Inbox triage + Centralized Mate. |
| **D2** | 2026-12-15 | **Direct terminal + Centralized Mate:** 1-click access to every card's running agent session (`Open in Rex` + `>_ Peek`) PLUS ONE persistent Centralized Mate (`snd-mate`) across all boards. |
| **D3** | 2026-12-15 | **Clawban UI beautification at WCAG 2.2 AA:** Column top accent bars, active/waiting/failed card glow borders, inline workflow stage rail, semantic chips, metrics strip, non-thrashing drawer inset, keyboard PR popover, `0.9x–1.3x` zoom. |
| **D4** | 2026-12-15 | **Build `/system-design` packet + 3x `/autoplan` + push & link issues:** Fix every finding across 3 full rounds, push spec & packet to `jthorare/agentic-workflow`, update `#4912` and create/link child milestone issues. |
| **D5** | 2026-12-15 | **Keep dedicated views + full in-Sindri Linear editing:** Preserve all 9 `TopBar` tabs (`Projects`, `Work`, `Agents`, etc.), host cohesive Boards Hub inside `Work` (`Board \| List \| Wall`), and support full in-Sindri Linear project creation/edits, project status updates, issue edits, and threaded comment replies via wired `sindri linear` so the owner never has to open Linear. |
| **D6** | 2026-12-15 | **4-harness Rex & issue attribution:** Map every agent session across Claude Code, Codex, Cursor, and Antigravity to its `(project, issue, PR)` and exact Rex pane (`REX_BLOCK`) via default-on `fleet-state.sh` + self-only `agent_bind` / `sindri session bind`, with 1-click `Open in Rex` (fallback `>_ Peek`) and `⌘K` jump. |
| **D7** | 2026-12-15 | **Harness-agnostic Sindri scaffolding + safe 2-tier self-healing:** Update `skills/_preamble.md`, `providers/lib.sh`, and hooks so all 4 harnesses use Sindri by default (`AW_SINDRI_DISABLE=1` opt-out) and run strictly allowlisted safe Tier-1 self-healing (`sindri --headless`, `views rebuild`, profiled `repo onboard`) with 5-min lockfile + 1-line report, or write `Aw.Redaction`-scrubbed local Tier-2 drafts (excluding expected policy refusals). |
| **D8** | 2026-12-15 | **Native T3-Code + `claw-machine` Harness Runtime & Subscription-First Quota Governor:** Loopback LLM Inference Proxy (`/sindri/proxy/{anthropic,openai,gemini}`), tokenized local MCP Gateway (`/sindri/gateway/mcp`), 4-provider Event Normalizer, declarative Policy Compiler, `claw-machine` T0–T3 adaptive router (non-colliding `@up`/`@wrong`/`@tier:t0..t3`, warm-cache stickiness, mutating-only risk floor, bounded `telemetry.db`), and fail-closed 3-stage Billing-Tier Quota Governor where **extra-usage/overage billing is strictly the final fallback** (opt-in, atomic daily cap reservation, scoped `(runId, maxGrantUsd, expiresAt)` approval, non-focus-stealing `NeedsYou` gate, visible `QuotaBadge`). |
| **D9** | 2026-12-15 | **Keyboard-first Multi-Pane Live Wall (`Work -> Wall`, `G L`) & Rex Wall Sync:** Simultaneous 2–6+ full-height `EmbeddedTerminalPane` columns (`TmuxTerminalPaneSource` control-mode/dirty-frame + `RexTerminalPaneSource`) with stable pinned `⌘1`–`⌘9` slots (never live-reordered while typing), collision-free `⌘⌥←`/`⌘⌥→`, `⌘⇧Z` zoom, `F6`/`⇧F6` focus escape, and `aw-meta-launch --viewer rex`-backed `sindri board wall <board>`. |
| **D10** | 2026-12-15 | **Stand-it-up-once Always-On Remote Access + Native Sindri iOS & Browser Head:** Zero per-session tunnel commands. One-time host setup (`sindri remote on` + `sindri remote pair` QR code, matching `rex server tailscale` ethos) serves `127.0.0.1:<port>` over private Tailnet HTTPS (`Tailscale-User-Login` + per-device Keychain token; `LoopbackBinding` never weakened). Access anywhere from **Native Sindri iOS (`Aw.Sindri.Ui.iOS`)**, responsive `/app` PWA, paired desktop `sindri-ui`, or Rex iOS/macOS app. |
| **D11** | 2026-12-15 | **Symmetric 4-Harness Centralized Memory & Papercut Rule Compiler:** Ingest non-managed user/agent memories and instruction files symmetrically from ALL 4 harnesses (Claude `CLAUDE.md`/`memory/*.md`, Codex `AGENTS.md`/`.agents/rules/`, Cursor `.cursor/rules/*.mdc`/`.cursorrules`, Antigravity `GEMINI.md`/rules/memories) into Sindri's existing `IMemoryStore` (`MemoryProvenance` + `MemoryDedupe` + `Aw.Redaction`), strip `<!-- sindri:memory:start/end -->` markers to guarantee zero sync loops, compile bounded managed projections back out to all 4 harnesses (`InstructionsCompiler`), and expose live `memory_search` + in-Sindri curation. |
| **D12** | 2026-12-15 | **Native `aw-meta` (`/meta`) Team Integration:** Complete `docs/csharp/meta.md` "Sindri absorbs it" — project `meta.db` lanes/obligations/`owner_questions`/gates/`CONTEXT HIGH`/`MEMORY LOW`/`USAGE LIMITED` directly into Boards, Needs-You, Quota Governor, and Centralized Mate; reuse `aw-meta-launch --viewer rex` (`tmux -L <board>` + `rex new`/`rex split`) for Live Wall Rex sync; delegate local repo gates in `pr-babysitter`/`pr-auto-settle` to `aw-meta gate-run`/`merge-check`/`merge-run` when a team config exists. |

## `/autoplan` 3-Round Review Audit Trail

| Round | Consolidated File | Verdicts (Prod / Arch / Design / DevEx / Sec) | Normalized Findings | Outcome |
|-------|-------------------|-----------------------------------------------|---------------------|---------|
| **Round 1** | `plans/sindri-clawban-boards-r1/consolidated-review.md` | BLOCKED (all 5 lenses + TLC formal check `BoardConcurrencyFixed.tla`: PASS, 60 states) | `R1-01`–`R1-15` (15 findings) | All 15 fixed; D5/D6/D7 folded in. |
| **Round 2** | `plans/sindri-clawban-boards-r2/consolidated-review.md` | BLOCKED (Arch & Design -> `NEEDS_WORK`, 0 Arch CRITICAL, A11y 4/5) | `R2-01`–`R2-11` (11 findings) | All 11 fixed; M1–M5 reached ship-ready; D8/D9 folded in. |
| **Round 3** | `plans/sindri-clawban-boards-r3/consolidated-review.md` | BLOCKED on new M6 + 4 residual seams (Product confirmed M1–M5 ship-ready) | `R3-01`–`R3-14` (14 findings) | All 14 fixed in final 7-Milestone / 13-PR packet; D10/D11/D12 integrated. |

## Milestones & PR Order (7 Milestones · 13 PRs)

- **M1 · Skill Workflows & Fast Worktrees:** PR 1 (`run_skill`), PR 2 (`CloveWorktrees` + 6 skill manifests)
- **M2 · Boards, 4-Harness Rex & Meta Attribution, Linear Editing & Clawban Polish:** PR 3 (Board/Meta/Linear backend + `fleet-state.sh` + `FocusRexSession`), PR 4 (Clawban WCAG AA UI + `EmbeddedTerminalPane` + Linear editors)
- **M3 · Minions-as-Workflows & Meta Gate Bridge:** PR 5 (`linear_move_state`, `board_settle`, `aw-meta` gate bridge), PR 6 (DAG templates)
- **M4 · Inbox Triage & Isolated Centralized Mate:** PR 7 (`triage_answer`, `standing-instructions`, `meta.db` obligations), PR 8 (Host-forwarded sandboxed `snd-mate`, `⌘⇧M`)
- **M5 · 4-Harness Sindri Scaffolding & Safe Self-Heal:** PR 9 (`_preamble.md`, `providers/lib.sh`, Tier-1/Tier-2 self-heal)
- **M6 · Native Harness Runtime, 4-Harness Memory Sync & Live Wall:** PR 10 (Loopback LLM Proxy, `claw-machine` T0–T3 Router, Fail-Closed Billing Governor, `telemetry.db`, Quota/Router UI), PR 11 (Tokenized MCP Gateway, Policy Compiler, D11 Symmetric 4-Harness Memory/Rule Compiler), PR 12 (Multi-Pane Live Wall `G L` + `aw-meta` Rex Wall Sync — decoupled, ships right after PR 4)
- **M7 · Always-On Remote Access & Native Sindri iOS Head:** PR 13 (Persistent Tailnet Serve, QR Device Pairing, `/app` PWA + `Aw.Sindri.Ui.iOS`)
