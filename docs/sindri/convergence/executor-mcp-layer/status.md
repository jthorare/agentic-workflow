# Status — `executor-mcp-layer`

- **Date:** 2026-12-17
- **State:** Draft (script-verified packet ready for tldraw rendering & review)
- **Title:** Executor MCP Layer, Compact Sindri Facade & Boot Diet
- **Roadmap alignment:** Reconciles `#4920` (Boards M6 PR 11 stdio reconnect + `notifications/tools/list_changed`, and D11 boot-diet memory pointer) and `#4239` (Turn-0 context budget & shell hygiene).

## Summary of Scope (4 PRs + 2 Closing Sweeps)
1. **PR 1 (`M1 · Unified Lazy MCP Layer`):** Wire Executor (`http://127.0.0.1:4312/mcp`, 6 lazy tools) into `setup.sh`, `providers/lib.sh`, all 4 providers (HTTP + bearer env ref for Claude/Codex/Cursor; `aw-executor-stdio` shim for Antigravity), `--no-executor` opt-out, and `DoctorRules.Executor`.
2. **PR 2 (`M2 · Compact Sindri & Zero-Restart Gateway`):** Shrink Sindri eager `tools/list` from 47+ tools to 8 core direct tools (`mcp.surface: compact|full`, default `compact`) while keeping long-tail tools callable via Executor; harden `GitRepoLocator` (`--git-common-dir` normalization, `worktree list --porcelain` primary checkout, unique `origin` fallback).
3. **PR 3 (`M2 · Compact Sindri & Zero-Restart Gateway`):** Ship `sindri gateway stdio` with bounded exponential backoff (`100ms..5s`, 30 s call cap, `SND-GW-002`) and SSE-driven MCP `notifications/tools/list_changed` on Sindri restart or `ToolkitSupervisor` state transitions.
4. **PR 4 (`M3 · Boot Diet & Shell Hygiene`):** Enforce `<= 2 KB` pointer `MEMORY.md` in `scripts/sync-memories.sh` (with prose extraction, timestamped backup, and `--dry-run` unified diff), add `aw:shell-hygiene` managed block across all 4 providers, and add Cursor `~/.cursor/rules/aw-gh-elevated.mdc`.
5. **Ph 5 (Performance sweep)** and **Ph 6 (Bug sweep)** closing phases.

## Open Questions (Owner: Joi)
1. **Q1:** Default-on Executor with `--no-executor` opt-out vs opt-in flag for one sprint?
2. **Q2:** Enable unique `origin` remote fallback in `GitRepoLocator` for standalone CoW clones (`clove` / T3), or restrict strictly to `--git-common-dir` + `worktree list`?
3. **Q3:** Keep `MEMORY.md` compaction explicit via `--compact-claude-memory` (with `setup.sh` warning when `> 2 KB`) vs automatic under `--with-memory-sync`?

## Reconciliation Notes
- `#4920` (Boards M6 PR 11): Covered directly by PR 3 (`sindri gateway stdio` + `notifications/tools/list_changed`) so all providers inherit zero-restart reload without per-provider client hacks.
- `#4920` (Boards M6 D11) & `#4239`: Covered directly by PR 4 (`scripts/sync-memories.sh` 2,048-byte pointer cap, mirroring Tanner's 20,178 B → 194 B drop, plus `aw:shell-hygiene` and `aw-gh-elevated.mdc`).
- Existing `SindriProfile` canonical hash: Unchanged when `mcp:` is omitted (`[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`).
