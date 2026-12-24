---
aw-doc: 1
id: executor-mcp-layer-tdd
kind: tdd
title: "Executor MCP Layer, Compact Sindri Facade & Boot Diet"
status: draft
generated: write_packet.py
source-sha256: ea327602a072ae71a0546ff0b82e2a482ded502bff71c68cf1ccb40fd1a62fba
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

## Questions

See [tdd.html#questions](tdd.html#questions).

## Decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 Wire Executor as the unified lazy MCP gateway across setup.sh and all four providers

### Ph2 Compact 8-tool Sindri direct facade and GitRepoLocator worktree resolution fix

### Ph3 Zero-restart sindri gateway stdio reconnect and notifications/tools/list_changed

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
- **REQ-5** When an agent runs inside a sibling linked worktree, a bare-repo worktree, or a copy-on-write clone with a unique matching origin remote, the git repo locator shall resolve that directory to the profiled repository name.
- **REQ-6** If two profiled repositories share the same normalized origin remote URL, the git repo locator shall refuse ambiguous remote matching and return no repository rather than guessing.
- **REQ-7** When Sindri restarts or a toolkit starts, stops, pauses, or resumes, the stdio gateway shall reconnect using bounded exponential backoff and emit a tools list changed notification to active clients within 500 milliseconds of recovery.
- **REQ-8** While Sindri remains unreachable beyond the 30-second call deadline, the stdio gateway shall return a structured JSON-RPC error instead of hanging indefinitely.
- **REQ-9** When memory compaction runs on a project memory index larger than 2,048 bytes, the sync script shall save a timestamped backup, preserve unindexed prose in a topic file, and write a pointer index of 2,048 bytes or fewer.
- **REQ-10** When setup installs provider rules, the installer shall write the shell-hygiene rule block for all four providers and install the elevated GitHub rule for Cursor without altering unrelated user rules.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | `executor_setup_dry_run`: running `./setup.sh --dry-run --providers claude,codex,cursor,antigravity` prints Executor registration steps for all four providers and writes zero files. | Ph1 |
| TP-2 | `executor_opt_out_retires_cleanly`: running `./setup.sh --no-executor` against temp `HOME`/`CODEX_HOME`/`CURSOR_DIR`/`ANTIGRAVITY_CONFIG_DIR` removes an existing `executor` entry while preserving user-defined MCP entries. | Ph1 |
| TP-3 | `executor_no_plaintext_secret_in_configs`: grep across generated `~/.claude.json`, `~/.codex/config.toml`, `~/.cursor/mcp.json`, and `~/.gemini/config/mcp_config.json` confirms the bearer token value never appears in plaintext. | Ph1 |
| TP-4 | `executor_stdio_shim_forwards_auth`: invoking `aw-executor-stdio` against a mock loopback HTTP MCP server forwards `initialize` and `tools/list` with `Authorization: Bearer <token>` and fails fast on 401 without echoing the token to stderr. | Ph1 |
| TP-5 | `doctor_executor_rules_unit`: `DoctorRules.Executor` unit tests cover reachable (`Ok`), opted-out (`Ok`), port-down (`Warn` with start fix), and unauthorized (`Fail` with token rotation fix). | Ph1 |
| TP-6 | `mcp_tool_table_compact_lists_eight_tools`: with `mcp.surface: compact` (and when `mcp:` is omitted), `McpToolTable.List` returns exactly the 8 core tools in deterministic order. | Ph2 |
| TP-7 | `mcp_tool_table_full_and_executor_catalog`: with `mcp.surface: full` or `X-Sindri-Catalog: full`, `McpToolTable.List` returns all static tools plus running toolkit tools, and `McpToolTable.Call` dispatches long-tail tools in both modes. | Ph2 |
| TP-8 | `profile_hash_unchanged_without_mcp_block`: serializing a `SindriProfile` with `Mcp = null` produces the exact canonical JSON hash of the previous schema version 1 profile. | Ph2 |
| TP-9 | `git_repo_locator_linked_and_bare_worktrees`: `GitRepoLocator.Locate` and `Place` resolve sibling linked worktrees, bare-repo worktrees, and symlinked subdirectories to the profiled `RepoName`. | Ph2 |
| TP-10 | `git_repo_locator_cow_clone_unique_origin`: `GitRepoLocator` resolves a `clove`-style standalone clone whose `origin` matches a unique profiled repo, and returns `null` when two profiled repos share the same `origin`. | Ph2 |
| TP-11 | `gateway_stdio_survives_sindri_restart`: start `sindri gateway stdio` against a test server, stop and restart the server on a new loopback port, verify the next `tools/call` succeeds automatically after backoff and emits `notifications/tools/list_changed`. | Ph3 |
| TP-12 | `gateway_stdio_emits_list_changed_on_toolkit_start_stop`: trigger a toolkit `Start` and `Stop` in `ToolkitSupervisor` and assert the stdio stdout stream receives two valid JSON-RPC `notifications/tools/list_changed` frames within 500 ms. | Ph3 |
| TP-13 | `gateway_stdio_bounded_backoff_never_hangs`: with the upstream server permanently down, verify an in-flight `tools/call` returns JSON-RPC error `-32001` (`SND-GW-002`) within the configured timeout budget (tested with fake `TimeProvider`). | Ph3 |
| TP-14 | `gateway_stdio_exits_cleanly_on_stdin_eof`: closing stdin terminates `sindri gateway stdio` with exit code 0 within 1 s and leaves zero orphaned background tasks. | Ph3 |
| TP-15 | `gateway_stdio_stdout_frame_purity`: inject warning logs and transient HTTP 503 responses and assert every line written to stdout parses as valid JSON-RPC 2.0. | Ph3 |
| TP-16 | `sync_memories_pointer_under_2kb`: given a 20 KB fixture `MEMORY.md` plus 12 topic files, `sync-memories.sh --compact-claude-memory` creates a backup, extracts inline prose to `legacy-notes-*.md`, and writes a pointer `MEMORY.md` strictly `<= 2048` bytes. | Ph4 |
| TP-17 | `sync_memories_dry_run_shows_diff_no_writes`: running `sync-memories.sh --dry-run --compact-claude-memory` prints a unified diff and leaves fixture files byte-for-byte identical. | Ph4 |
| TP-18 | `sync_memories_idempotent_rerun`: running `sync-memories.sh --compact-claude-memory` twice produces zero changes and creates no duplicate backups on the second run. | Ph4 |
| TP-19 | `shell_hygiene_installed_all_four_providers`: running provider install helpers against temp homes writes the `aw:shell-hygiene` block into Claude `CLAUDE.md`, Codex `AGENTS.md`, Antigravity `GEMINI.md`, and Cursor `~/.cursor/rules/aw-shell-hygiene.mdc` without touching surrounding text. | Ph4 |
| TP-20 | `cursor_gh_elevated_rule_installed`: `cursor_install_voice` writes `~/.cursor/rules/aw-gh-elevated.mdc` with valid YAML frontmatter (`alwaysApply: true`) and leaves existing user `.mdc` files untouched. | Ph4 |
| TP-21 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph5 |
| TP-22 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph6 |
