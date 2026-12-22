# What changed since the last review

- Setup requires a real call after credential expiry and checks that children inherit no credentials.
- Setup reports each active route and exits 1 if any provider fails.
- Explicit full mode overrides compact discovery. Switching checkouts requires a new session.
- Executor limits concurrent catalog reads. The gateway combines pending notices when output stalls.
- Memory recovery runs before scanning. Restore selects a backup by path and preserves competing edits.
- Setup help covers migration and doctor explains how to undo a full-mode override.
- Compaction checks free space before writing. Startup tests hold shell instructions constant.
- Both closing sweeps state who can accept exceptions and how to close findings.

## Scope and decisions

Joi approved the plan on December 21. The December 17 draft left the first three questions open. See $AW_DIR/plans/2026-12-21-sindri-executor-mcp/interview.md and plan.md.

- D1 "Enable Executor and compact mode by default."
- D2 "Require clone registration."
- D3 "Compact MEMORY.md explicitly."
- D4 "Measure 500 ms from tools/list readiness."
- D5 "Yes, looks good - go ahead and start system-design." This confirms the acceptance tests in plan.md including the token limit, live changes and recovery.
- D6 "Yes, approve the three Mermaid SVGs as final and finish system-design."

## Surfaces and counts

Sindri lenses, query and neighbors returned SND-CONTEXT-003. Fetch could not lock origin/HEAD. git ls-remote origin HEAD matched origin/main at 1712d661a4. GitHub CLI lacked authentication. The interview supplies the requirements.

- [Setup](map-screens.md) uses two CLI and two JSON writers. Check both Claude Xcode paths.
- [Catalog and memory](map-data.md) count eight compact tools and three mirror destinations.
- [Gateway and identity](map-services.md) show how a two-second poll misses changes. Keep the existing Git identity checks.

## TDD notes

The readiness marker and stream protocol are proposals. No database or application screen changes. The product page describes CLI behavior. The issue estimate of 58,000 tokens lacks a comparable sample. No setup, memory rewrite or production measurement ran.

The overview retains its tldraw export. The final Mermaid diagrams are [live refresh](diagrams/boot-flow.svg), [repository lookup](diagrams/worktree-resolve.svg) and [PR order](diagrams/pr-dag.svg) (D6).

## Tracker

[Executor MCP (#5510)](https://github.com/jthorare/agentic-workflow/issues/5510) remains the tracker. The design packet is complete. Implementation and both closing sweeps remain separate work.

## Verification

[Render review](shots/review.md) passed at 1280 and 390 px. Inspected all 18 slides and opened all four PR dialogs. Sindri library validation passed. Checked 18 manifest paths and eight section anchors. Playwright used the available Chromium headless shell build 1243 because build 1259 was absent.

The December 17 native canvas contains the obsolete origin fallback. Use the final SVGs linked above for review and implementation.


## Round 3 design checks

The first-party Executor v1 build and native adapters are proposed implementation work. No compatible provider version has been demonstrated. Keep direct routes until the real transport tests pass. The previous round covered registration isolation, private launch credentials, scoped calls, fresh discovery and retained memory files. The review ledger records the incoming findings pending re-review.

| Finding | Design and test coverage |
|---|---|
| R1-07 | PR 3 · Stalled reader |
| R1-09 | PR 4 · Second copy runs out of space |
| R1-11 | ROI and PR 4 · Missing counts and fixed input |
| R1-13 | PR 2 · Restore the prior surface |
| R1-14 | PR 1 · Migration help |
| R1-15 | PR 4 · Private topic aliases |
| R1-16 | Performance sweep · Written exception |
| R1-17 | Bug sweep · Written closure |
| R1-18 | PR 4 · Matched shell instructions |
| R3-01 | PR 1 · Real calls after expiry |
| R3-02 | PR 4 · Forced termination during both moves |
| R3-03 | PR 3 · Concurrent catalog reads |
| R3-04 | PR 1 · Checkout switch |
| R3-05 | PR 4 · Restore by backup path |
| R3-06 | PR 2 · Partial failure |
| R3-07 | PR 1 · Child process isolation |
| R3-08 | PR 2 · Explicit full mode |
