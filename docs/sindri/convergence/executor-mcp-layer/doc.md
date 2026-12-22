---
aw-doc: 1
id: executor-mcp-layer-tdd
kind: tdd
title: "Executor MCP Layer, Compact Sindri Facade & Boot Diet"
status: draft
generated: write_packet.py
source-sha256: e46f7344552f89ab0af79ce474deb630a7431a875870103b044bfbf2e13d958e
repos: [jthorare/agentic-workflow]
---

# Executor MCP Layer, Compact Sindri Facade & Boot Diet

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI & Data-Analysis Plan

See [tdd.html#roi](tdd.html#roi).

## Unified Lazy MCP Gateway Across All Four Providers

See [tdd.html#architecture](tdd.html#architecture).

## Compact Sindri Facade, Worktree Resolution & Zero-Restart Gateway

See [tdd.html#design](tdd.html#design).

## Requirements

See [tdd.html#requirements](tdd.html#requirements).

## PR Order & Closing Sweeps

See [tdd.html#prs](tdd.html#prs).

## Decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 Wire Executor as the unified lazy MCP gateway across setup.sh and all four providers

### Ph2 Default to eight Sindri tools and require standalone clone registration

### Ph3 Notify active sessions when Sindri is ready or a toolkit changes

### Ph4 Boot diet pointer MEMORY.md, aw:shell-hygiene global rule, and Cursor aw-gh-elevated.mdc

### Ph5 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph6 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When a user runs setup without the opt-out flag, the installer shall register Executor on loopback for Claude Code, Codex, Cursor, and Antigravity without writing plaintext bearer tokens into provider config files.
- **REQ-2** When a user runs setup with the no-executor flag, the installer shall remove the executor MCP registration from every selected provider and leave all user-owned MCP entries unchanged.
- **REQ-3** Where the profile omits the MCP surface setting or sets it to compact, Sindri's tool listing shall return exactly the eight core direct tools while still allowing direct or proxied execution of long-tail tools.
- **REQ-4** When the profile sets the MCP surface to full, Sindri's tool listing shall return all static tools plus every running toolkit tool on save without requiring a rebuild.
- **REQ-5** When a linked worktree shares a registered Git directory, Sindri shall resolve its profiled checkout.
- **REQ-6** If a standalone clone lacks registration, Sindri shall reject lookup even when its origin matches exactly one profiled repo.
- **REQ-7** When a replacement server can answer tools/list, the gateway shall finish writing notifications/tools/list_changed within 500 ms.
- **REQ-8** When a toolkit change becomes visible, the gateway shall notify active sessions within 500 ms even if compact tool names stay identical.
- **REQ-9** When --compact-claude-memory is absent, setup and sync shall leave MEMORY.md intact.
- **REQ-10** While Sindri remains unreachable beyond the 30-second call deadline, the stdio gateway shall return a structured JSON-RPC error instead of hanging indefinitely.
- **REQ-11** When memory compaction runs on a project memory index larger than 2,048 bytes, the sync script shall save a timestamped backup, preserve unindexed prose in a topic file, and write a pointer index of 2,048 bytes or fewer.
- **REQ-12** When setup installs provider rules, the installer shall write the shell-hygiene rule block for all four providers and install the elevated GitHub rule for Cursor without altering unrelated user rules.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | Run setup twice in each isolated provider home. Verify a single Executor entry, one direct Sindri endpoint, one route per upstream and a successful long-tail call. Repeat with a conflicting user entry, an edited entry and an offline service. Check that opt-out preserves user configuration. | Ph1 |
| TP-2 | Compare fresh sessions before and after setup with the same repo, prompt, memory fixture and integrations. Record startup tokens before the first tool call separately for each provider. Reject any result at or above 12,000 or any missing integration. | Ph1 |
| TP-3 | Seed a unique fake token. Check all generated configs, installer logs, doctor text, JSON and stderr for that value on success, 401 and timeout. | Ph1 |
| TP-4 | `executor_setup_dry_run`: running `./setup.sh --dry-run --providers claude,codex,cursor,antigravity` prints Executor registration steps for all four providers and writes zero files. | Ph1 |
| TP-5 | `executor_opt_out_retires_cleanly`: running `./setup.sh --no-executor` against temp `HOME`/`CODEX_HOME`/`CURSOR_DIR`/`ANTIGRAVITY_CONFIG_DIR` removes an unchanged toolkit-owned `executor` entry while preserving user-defined MCP entries. | Ph1 |
| TP-6 | `executor_no_plaintext_secret_in_configs`: grep across generated `~/.claude.json`, `~/.codex/config.toml`, `~/.cursor/mcp.json`, and `~/.gemini/config/mcp_config.json` confirms the bearer token value never appears in plaintext. | Ph1 |
| TP-7 | `executor_stdio_shim_forwards_auth`: invoking `aw-executor-stdio` against a mock loopback HTTP MCP server forwards `initialize` and `tools/list` with `Authorization: Bearer <token>` and fails fast on 401 without echoing the token to stderr. | Ph1 |
| TP-8 | `doctor_executor_rules_unit`: `DoctorRules.Executor` unit tests cover reachable (`Ok`), opted-out (`Ok`), port-down (`Warn` with start fix), and unauthorized (`Fail` with token rotation fix). | Ph1 |
| TP-9 | For omitted and explicit compact settings, assert this exact order: `sindri_status`, `sindri_queue`, `sindri_item`, `sindri_request`, `sindri_handoff`, `agent_bind`, `worktree_create`, `workflow_run`. | Ph2 |
| TP-10 | Call `workflow_blocks` in compact mode. Assert explicit full mode and Executor's catalog request both include it. | Ph2 |
| TP-11 | Check that a linked worktree resolves to the main registration. Check that a sibling clone with the same remote returns no repo from `Locate` and no name from `Place`. Register the clone and assert both methods return its own name. | Ph2 |
| TP-12 | Restart on a different port after an outage longer than five seconds. Mark readiness at the server, delay the watcher, and assert exactly one complete notification within 500 ms of readiness. Reject premature notifications on failed probes. | Ph3 |
| TP-13 | Start, pause, resume, reload and stop a toolkit with both compact and full discovery. Assert a notification within 500 ms of each effective transition, even with eight unchanged names. Verify the next full listing. | Ph3 |
| TP-14 | Replay a snapshot and simulate an unsuccessful start. Expect no duplicate frame. Drop the stream across a revision and verify recovery. | Ph3 |
| TP-15 | Retain coverage of `SND-GW-002` after the retry budget, no replay after an ambiguous tool failure, valid JSON-RPC lines and clean stdin EOF. | Ph3 |
| TP-16 | Run setup with and without `--with-memory-sync` against 2,048-byte and 2,049-byte files. Only the larger file triggers a warning. Neither file changes. Plain memory sync also preserves both sources. | Ph4 |
| TP-17 | Exercise multibyte prose, duplicate topic names and more links than fit. Follow the generated pointer to recover every topic and all prose. Restore the backup and compare byte for byte. Simulate a failed backup and verify that the source stays intact. | Ph4 |
| TP-18 | `sync_memories_pointer_under_2kb`: given a 20 KB fixture `MEMORY.md` plus 12 topic files, `sync-memories.sh --compact-claude-memory` creates a backup, extracts inline prose to `legacy-notes-*.md`, and writes a pointer `MEMORY.md` strictly `<= 2048` bytes. | Ph4 |
| TP-19 | `sync_memories_dry_run_shows_diff_no_writes`: running `sync-memories.sh --dry-run --compact-claude-memory` prints a unified diff and leaves fixture files byte-for-byte identical. | Ph4 |
| TP-20 | `sync_memories_idempotent_rerun`: running `sync-memories.sh --compact-claude-memory` twice produces zero changes and creates no duplicate backups on the second run. | Ph4 |
| TP-21 | `shell_hygiene_installed_all_four_providers`: running provider install helpers against temp homes writes the `aw:shell-hygiene` block into Claude `CLAUDE.md`, Codex `AGENTS.md`, Antigravity `GEMINI.md`, and Cursor `~/.cursor/rules/aw-shell-hygiene.mdc` without touching surrounding text. | Ph4 |
| TP-22 | `cursor_gh_elevated_rule_installed`: `cursor_install_voice` writes `~/.cursor/rules/aw-gh-elevated.mdc` with valid YAML frontmatter (`alwaysApply: true`) and leaves existing user `.mdc` files untouched. | Ph4 |
| TP-23 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph5 |
| TP-24 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph6 |
