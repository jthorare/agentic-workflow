# Sindri Clawban Boards, Native Harness Runtime, 4-Harness Memory Sync, `aw-meta` Integration & Always-On Remote

**Status:** Owner-approved design (D1–D12), vetted across 3 rounds of 5-lens `/autoplan` + TLC formal check (`BoardConcurrencyFixed.tla`, PASS) · **Date:** 2026-12-15 · **Umbrella Issue:** [#4912](https://github.com/jthorare/agentic-workflow/issues/4912) · **System-Design Packet:** [`2026-12-15-sindri-clawban-boards/`](./2026-12-15-sindri-clawban-boards/)

## Packet Index

- **Structured Design Doc (library-validated):** [`doc.md`](./2026-12-15-sindri-clawban-boards/doc.md) & [`packet.json`](./2026-12-15-sindri-clawban-boards/packet.json)
- **Living Status & Decisions (D1–D12):** [`status.md`](./2026-12-15-sindri-clawban-boards/status.md)
- **Interactive Working TDD (13 PR deep dives):** [`tdd.html`](./2026-12-15-sindri-clawban-boards/tdd.html)
- **Shareable TDD & Eng-Review Deck (21 slides):** [`tdd-share.html`](./2026-12-15-sindri-clawban-boards/tdd-share.html) · [`deck.html`](./2026-12-15-sindri-clawban-boards/deck.html)
- **Product & Design Page + Board Mockup:** [`product-design.html`](./2026-12-15-sindri-clawban-boards/product-design.html) · [`shots/board-mockup.png`](./2026-12-15-sindri-clawban-boards/shots/board-mockup.png)
- **Diagrams:** [`architecture.svg`](./2026-12-15-sindri-clawban-boards/diagrams/architecture.svg) · [`card-lifecycle.svg`](./2026-12-15-sindri-clawban-boards/diagrams/card-lifecycle.svg) · [`triage-mate.svg`](./2026-12-15-sindri-clawban-boards/diagrams/triage-mate.svg)
- **3-Round `/autoplan` Audit Trail:** [`r1-consolidated.md`](./2026-12-15-sindri-clawban-boards/reviews/r1-consolidated.md) · [`r2-consolidated.md`](./2026-12-15-sindri-clawban-boards/reviews/r2-consolidated.md) · [`r3-consolidated.md`](./2026-12-15-sindri-clawban-boards/reviews/r3-consolidated.md)

## Locked Owner Decisions (D1–D12)

1. **D1 (Full 4-phase Clawban scope):** `run_skill` + `clove`, Board UI + Clawban visual polish, Minion-as-Workflows + Linear auto-move, Inbox triage + Centralized Mate.
2. **D2 (Direct card terminal + ONE Centralized Mate):** 1-click access to every card's running session (`Open in Rex` + `>_ Peek`) plus ONE persistent host-forwarded Centralized Mate (`snd-mate`, `⌘⇧M`).
3. **D3 (Clawban WCAG 2.2 AA polish):** Column accent bars, active/waiting/failed glow borders, inline stage rail, semantic chips, keyboard PR popover, `0.9x–1.3x` zoom.
4. **D4 (Packet + 3x `/autoplan` + Repo push + Linked issues):** Full `/system-design` packet vetted through 3 rounds of 5-lens `/autoplan`, pushed to `jthorare/agentic-workflow`, and linked across `#4912` and 7 child milestone issues.
5. **D5 (Dedicated tabs intact + Full in-Sindri Linear editing):** Preserve all 9 `TopBar` tabs, host `Board | List | Wall` inside `Work` (`G B` / `G L`), and wire `sindri linear` for in-Sindri Linear project create/edit/status-updates + threaded comment replies (`context.db` `0038`) without colliding with `sindri project edit`.
6. **D6 (4-harness Rex & issue attribution):** Default-on `fleet-state.sh` captures `REX_BLOCK` across Claude Code, Codex, Cursor, and Antigravity + self-only `agent_bind` + regex-validated `Open in Rex` (degrading cleanly to `>_ Peek` on `SND-BOARD-005`).
7. **D7 (4-harness Sindri scaffolding + Safe 2-tier self-healing):** Universal `skills/_preamble.md` + `providers/lib.sh` (`AW_SINDRI_DISABLE=1` opt-out); strict 3-command Tier-1 ops heal (`sindri --headless`, `views rebuild`, profiled `repo onboard`) with 5-min lockfile + depth guard; deterministic `Aw.Redaction`-scrubbed local Tier-2 drafts excluding policy refusals.
8. **D8 (Native T3 + `claw-machine` Harness Runtime & Fail-Closed Billing Governor):** Loopback LLM Inference Proxy (`/sindri/proxy/{anthropic,openai,gemini}`), per-session tokenized MCP Gateway (`/sindri/gateway/mcp`), 4-provider Event Normalizer, dry-run-first Policy Compiler, `claw-machine` T0–T3 router (non-colliding human-only `@up`/`@wrong`/`@tier:` below Step-5 mutating risk floor, warm-cache stickiness, rotating `telemetry.db`), and fail-closed 3-stage Billing Governor where **extra-usage billing is strictly the final fallback** (opt-in, atomic `ReserveQuotaSlot`, scoped grant, non-focus-stealing `NeedsYou` gate).
9. **D9 (Decoupled Keyboard Multi-Pane Live Wall `G L` + Rex Wall Sync):** 2–6+ simultaneous dual-source tmux/Rex columns (`EmbeddedTerminalPane`, max 6 visible WebSockets, per-pane paste buffers), stable pinned `⌘1`–`⌘9` + `BringIntoView()` (no live reordering while typing), `⌘⌥←`/`⌘⌥→`, `⌘⇧Z` zoom, `F6` escape, and `aw-meta-launch --viewer rex` tiling.
10. **D10 (Stand-It-Up-Once Always-On Remote & Native Sindri iOS Head):** Zero per-session tunnel commands. One-time `sindri remote on` + `sindri remote pair` QR code serves loopback `127.0.0.1` over private Tailnet HTTPS (`Tailscale-User-Login` + revocable Keychain device token, `ledger.db` `0025`), powering an instant `/app` PWA, paired desktop `sindri-ui`, and native Avalonia iOS app (`Aw.Sindri.Ui.iOS`).
11. **D11 (Symmetric 4-Harness Centralized Memory & Papercut Rule Compiler):** Symmetric `IMemoryIngestAdapter` across Claude, Codex, Cursor, and Antigravity (stripping `<!-- sindri:memory:start/end -->` markers for zero loops) -> existing `IMemoryStore` (`MemoryDedupe` + `MemoryProvenance` + `Aw.Redaction`) -> bounded `InstructionsCompiler` projection back to all 4 harnesses + live `memory_search` + in-Sindri curation.
12. **D12 (Native `aw-meta` `/meta` Integration):** Complete `docs/csharp/meta.md` "Sindri absorbs it": read-only `meta.db` projection onto Boards, `NeedsYou`, Quota Governor, and Mate; `aw-meta-launch --viewer rex` for Rex Wall tiling; `meta_gate_run` workflow block delegating local PR gates to `aw-meta gate-run`/`merge-check`/`merge-run`.

## Milestone & PR Map (7 Milestones · 13 PRs)

| Milestone | PR | Spec | Summary |
|-----------|----|------|---------|
| **M1 · Skill Workflows & Fast Worktrees** | PR 1 | [`prs/pr-01.md`](./2026-12-15-sindri-clawban-boards/prs/pr-01.md) | `run_skill` graph block with D7 push approval, input fencing & waiting-skips-idle |
| **M1 · Skill Workflows & Fast Worktrees** | PR 2 | [`prs/pr-02.md`](./2026-12-15-sindri-clawban-boards/prs/pr-02.md) | Hardened opt-in `CloveWorktrees` (RW->RO `.git` overlay + host `git -c` + canary) & 6 ship-loop `block.yaml` manifests |
| **M2 · Boards, Rex & Meta Attribution, Linear & Polish** | PR 3 | [`prs/pr-03.md`](./2026-12-15-sindri-clawban-boards/prs/pr-03.md) | Board ledger, `views.db` `0018`, `context.db` `0038`, `meta.db` projection, wired `sindri linear`, 4-harness `REX_BLOCK` & `FocusRexSession` |
| **M2 · Boards, Rex & Meta Attribution, Linear & Polish** | PR 4 | [`prs/pr-04.md`](./2026-12-15-sindri-clawban-boards/prs/pr-04.md) | Clawban WCAG AA Avalonia theme, 9-tab `Work -> Board`, full Linear editors & dual-source `EmbeddedTerminalPane` |
| **M3 · Minions-as-Workflows & Meta Gate Bridge** | PR 5 | [`prs/pr-05.md`](./2026-12-15-sindri-clawban-boards/prs/pr-05.md) | Host-composed `linear_move_state`, owner-activated `board_settle` & `meta_gate_run` bridge |
| **M3 · Minions-as-Workflows & Meta Gate Bridge** | PR 6 | [`prs/pr-06.md`](./2026-12-15-sindri-clawban-boards/prs/pr-06.md) | 7 valid single-trigger DAG lifecycle templates (`idea-to-pr`, unrolled `bug-to-pr`, split `pr-babysitter-*`, `pr-auto-settle`) |
| **M4 · Inbox Triage & Isolated Centralized Mate** | PR 7 | [`prs/pr-07.md`](./2026-12-15-sindri-clawban-boards/prs/pr-07.md) | Owner-activated `triage_answer`, reserved `standing-instructions`/`router-corrections`, `views.db` `0019` & `aw-meta` owner queue |
| **M4 · Inbox Triage & Isolated Centralized Mate** | PR 8 | [`prs/pr-08.md`](./2026-12-15-sindri-clawban-boards/prs/pr-08.md) | Host-forwarded sandboxed Centralized Mate (`snd-mate`), `McpRouteMetadata` RO allowlist & `⌘⇧M` drawer |
| **M5 · 4-Harness Scaffolding & Safe Self-Heal** | PR 9 | [`prs/pr-09.md`](./2026-12-15-sindri-clawban-boards/prs/pr-09.md) | Universal `skills/_preamble.md` + `providers/lib.sh` + strict 3-cmd Tier-1 self-heal & redacted local Tier-2 drafts |
| **M6 · Native Harness Runtime, Memory Sync & Wall** | PR 10 | [`prs/pr-10.md`](./2026-12-15-sindri-clawban-boards/prs/pr-10.md) | Loopback LLM Proxy, `claw-machine` T0–T3 Router (`@up`/`@wrong`), Fail-Closed Billing Governor, `telemetry.db` & Quota/Router UI |
| **M6 · Native Harness Runtime, Memory Sync & Wall** | PR 11 | [`prs/pr-11.md`](./2026-12-15-sindri-clawban-boards/prs/pr-11.md) | Per-session tokenized `/sindri/gateway/mcp`, dry-run-first Policy Compiler & symmetric 4-harness Memory/Rule Compiler (D11) |
| **M6 · Native Harness Runtime, Memory Sync & Wall** | PR 12 | [`prs/pr-12.md`](./2026-12-15-sindri-clawban-boards/prs/pr-12.md) | Decoupled Keyboard Multi-Pane Live Wall (`Work -> Wall`, `G L`, pinned `⌘1`–`⌘9`) & `aw-meta` Rex Wall Sync (ships right after PR 4) |
| **M7 · Always-On Remote & Native Sindri iOS Head** | PR 13 | [`prs/pr-13.md`](./2026-12-15-sindri-clawban-boards/prs/pr-13.md) | Persistent Tailnet Serve (`sindri remote on/pair`), `ledger.db` `0025`, `/app` PWA & native Avalonia iOS app (`Aw.Sindri.Ui.iOS`) |
