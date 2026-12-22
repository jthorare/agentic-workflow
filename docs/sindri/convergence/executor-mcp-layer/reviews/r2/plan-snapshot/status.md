# What changed since the last review

- Each provider switches to compact discovery only after its own probe passes.
- Fresh launches retrieve credentials privately and verify Executor on every connection.
- Delegated calls stay bound to the launching session and checkout.
- Executor reads the full catalog for each lookup and call.
- Compaction keeps the displaced file and never overwrites a competing save.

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

[Render review](shots/review.md) passed at 1280 and 390 px. Inspected all 18 slides and opened the first PR dialog. Sindri library validation passed. Checked 18 manifest paths and eight section anchors. Playwright used the available Chromium headless shell build 1243 after the download for build 1260 failed.

The December 17 native canvas contains the obsolete origin fallback. Use the final SVGs linked above for review and implementation.
