---
aw-doc: 1
id: executor-mcp-layer-tdd
kind: tdd
title: "Executor MCP and session startup"
status: draft
generated: write_packet.py
source-sha256: cc4164c4539c5ddd22512e72120cb8d811ee45d642d812cafc4e6b55209e2106
---

# Executor MCP and session startup

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Make discovery reversible

See [tdd.html#setup](tdd.html#setup).

## Keep repository checks

See [tdd.html#identity](tdd.html#identity).

## Detect changes behind a stable list

See [tdd.html#refresh](tdd.html#refresh).

## Keep prose recoverable

See [tdd.html#memory](tdd.html#memory).

## Acceptance checks

See [tdd.html#requirements](tdd.html#requirements).

## Delivery order

See [tdd.html#prs](tdd.html#prs).

## Rollout and rollback

See [tdd.html#risks](tdd.html#risks).

## Phases

### Ph1 Register Executor across four providers

### Ph2 List eight Sindri tools after Executor passes setup

### Ph3 Notify idle agents when Sindri or a toolkit restarts

### Ph4 Keep memory readable on demand and install shell rules

### Ph5 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph6 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When a provider passes setup without an explicit preference, Sindri shall list eight tools for that registration (D1).
- **REQ-2** When a provider starts, its first input shall contain fewer than 12,000 tokens (D5).
- **REQ-3** When setup or doctor runs, configuration and diagnostics shall contain no plaintext bearer (D5).
- **REQ-4** When Git identifies a registered main checkout, Sindri shall resolve the linked worktree (D2).
- **REQ-5** If a standalone clone lacks registration, Sindri shall refuse repository calls even with a matching origin (D2).
- **REQ-6** When tools/list becomes ready after restart or a live toolkit change commits, the gateway shall flush a change notice within 500 ms without an agent restart (D4, D5).
- **REQ-7** When the owner explicitly compacts an oversized index, the pointer shall fit in 2,048 bytes and the original shall remain recoverable (D3, D5).
- **REQ-8** While no recovery or explicit compaction is pending, ordinary sync shall leave MEMORY.md unchanged (D3).

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | setup_matrix: In disposable homes, run all four providers twice with and without the iOS pack. Assert one route per upstream and no second-run diff. | Ph1 |
| TP-2 | ownership: Seed a user Executor entry, a manual integration and a changed managed entry. Preserve each on install and opt-out. Restore migrated routes on opt-out. | Ph1 |
| TP-3 | dry_run: Compare files and processes before and after dry-run. Expect no changes and no credential values. | Ph1 |
| TP-4 | transports: Gate migration on a real cold desktop and CLI run per supported entry point with no setup environment. Force expiry between two read calls, verify a new bearer, successful second response and rejected old bearer. Deny renewal and verify zero dispatch. Switch between two registered checkouts, reject the old resume and verify a fresh session succeeds. Exercise three HTTP clients and the stdio shim against a fake listener. Verify all six names and a successful upstream call. Run registered and unregistered checkouts concurrently through Executor. Only the registered session succeeds. Assert zero upstream actions on scope override, missing binding and cross-session resume. Reject redirects and foreign listeners. After setup exits, relaunch without inherited variables. Replace the listener, reconnect all clients and doctor, verify zero sentinel bytes arrive, then restore and retry. | Ph1 |
| TP-5 | failure_recovery: Simulate missing credentials, a 401, missing discovery tools and a failed config write. Retain the prior working routes. Repeat with unavailable credential storage and unsupported trust settings. | Ph1 |
| TP-6 | doctor_redaction: Check disabled, healthy, offline, unauthorized and incomplete catalogs. Search configs, argument lists, logs, stderr and both doctor formats for a sentinel bearer. From each real client launch a shell, hook, MCP child and grandchild. Check their environment, inherited descriptors and broker access. Expect zero sentinel matches and no usable channel. Refuse migration on leakage. | Ph1 |
| TP-7 | setup_ready_lists_eight: Run setup twice against a healthy fixture. Verify the ordered eight names from McpCompactSurfaceTests and unchanged profile bytes and canonical hash. | Ph2 |
| TP-8 | profile_precedence: With explicit full and successful setup, verify the summary reports full and tools/list includes context_query beyond the eight. Explicit compact stays compact. Omitted surface without a marker stays full. | Ph2 |
| TP-9 | failed_setup: Fail initial Codex discovery after Claude succeeds. Expect exit 1, Claude Executor compact and Codex direct full. Assert both rows include reasons and a Codex-only retry. Retry successfully and expect exit 0. Fail a subsequent Codex upgrade and expect exit 1 with its prior working Executor routes and marker intact. Upgrade Claude alone with a legacy Codex gateway and check Codex still lists the full catalog. Configure both, then opt out Codex and verify exit 0, Codex direct full and Claude still compact. Repeat with --no-executor and verify dry-run changes nothing. | Ph2 |
| TP-10 | full_index: Request X-Sindri-Catalog full under compact mode. Discover a running toolkit and call an unlisted tool by name. Verify repo mismatch still fails. | Ph2 |
| TP-11 | linked_checkout: Resolve a linked checkout and a bare repo worktree to their registered roots. | Ph2 |
| TP-12 | standalone_clone: Reject a standalone clone with the same unique origin. Register its path and verify it resolves only to its own entry. | Ph2 |
| TP-13 | restart_ready: Keep stdin open through an outage longer than the call deadline. Restart on a new port. Measure from the first successful server-side tools/list response to a complete stdout notification. With stdout draining continuously, require at most 500 ms and a successful next call without restarting the agent. | Ph3 |
| TP-14 | live_revision: Time start, stop, pause, resume and crash replacement separately from each committed change. Require a notification within 500 ms in full and compact modes, even with eight identical names. Through Executor search, describe and call a newly started tool. Stop it and verify all three fail. Break full discovery and verify no stale dispatch. Hold four full requests open across providers and issue six more. Assert four enumerations and six immediate catalog_busy errors with zero dispatches. Cancel one fetch, remove a tool and retry to prove the permit returns and the schema is fresh. Record full-list latency and peak process memory against a single request on the same catalog. | Ph3 |
| TP-15 | stream_gap: Disconnect the stream, change the toolkit, then reconnect. Require one refresh for the missed revision and none for a repeated snapshot. Reject stale revisions within a generation. | Ph3 |
| TP-16 | call_safety: Interrupt a tool call after dispatch. Verify no replay, valid JSON-RPC lines and clean cancellation of the watcher on stdin EOF. Stall stdout until a frame blocks, then commit 100 revisions. Assert at most one pending snapshot. Resume reading and verify intact frames and one follow-up notice for the latest revision. Repeat with stdin EOF while blocked and require shutdown without waiting for the reader. Record stalls separately from the draining-reader timing test. | Ph3 |
| TP-17 | legacy_poll: Return HTTP 404 on the stream route. Verify the prior polling behavior still detects a changed listing. Record the missing timing guarantee as a rollout failure. | Ph3 |
| TP-18 | byte_boundary: Use 2,048 and 2,049 byte fixtures with multibyte text. Only the second warns. Normal setup and memory sync preserve both sources. | Ph4 |
| TP-19 | preview: Capture the unified diff in a disposable home. Compare the complete directory before and after preview. Expect zero changes. | Ph4 |
| TP-20 | round_trip: Compact a prose-only file with mixed line endings and no final newline. Follow the pointer and compare both independent copies with the original. With two timestamped backups, run the printed preview and verify zero writes. Apply the matching command and compare exact bytes. Expect exit 0. Try the wrong backup and an edited pointer separately. Expect exit 1 and no replacement. | Ph4 |
| TP-21 | interruption: Exhaust space during the second copy and verify the source stays live. Inject a failed backup, a topic collision and both open-handle writes and rename saves after the final comparison. Verify every edit survives at the live or retained path and conflicts report recovery paths. Kill compact and restore after journaling, moving and publishing, then kill recovery after relinking. Restart twice with and without a competing save. Require an intact index, retained edits, reported conflicts and idempotent recovery. Repeat successful compaction and expect no extra copies. | Ph4 |
| TP-22 | isolation: Run compaction alone and then sync with symlink and hard-link aliases of the private topic and backup. Verify no original prose reaches the mirror or provider indexes. Confirm unrelated topics still sync. | Ph4 |
| TP-23 | rules: Run setup twice for all providers. Verify one hygiene rule per provider, one Cursor elevation rule and unchanged surrounding instructions. Exercise dry-run and rollback. | Ph4 |
| TP-24 | startup: Use the same pinned repo, prompt and integrations across Claude Code, Codex, Cursor and Antigravity. Include installed rules and memory in each cold start. Require fewer than 12,000 tokens per provider. Fail on missing native counts or fixed input alone reaching the limit. Match shell rules byte for byte within each pair and report their separate cost. | Ph4 |
| TP-25 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph5 |
| TP-26 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph6 |
