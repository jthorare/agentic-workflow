# Executor MCP and session startup

## What changed since the last review

- Enable Executor and the eight-tool Sindri catalog by default. Keep --no-executor and explicit full mode.
- Resolve linked worktrees through Git. Require separate registration for standalone clones, even with a matching origin.
- Warn above 2,048 bytes. Only --compact-claude-memory may rewrite MEMORY.md.
- Measure the 500 ms restart deadline from tools/list readiness to the completed notification on stdout.

## Owner decisions · 2026-12-21

- D5. Enable Executor and the eight-tool Sindri catalog by default. Keep --no-executor and explicit full mode.
- D6. Resolve linked worktrees through Git. Require separate registration for standalone clones, even with a matching origin.
- D7. Warn above 2,048 bytes. Only --compact-claude-memory may rewrite MEMORY.md.
- D8. Measure the 500 ms restart deadline from tools/list readiness to the completed notification on stdout.

## Scope and evidence

Joi confirmed the design scope for [Executor MCP (#5510)](https://github.com/jthorare/agentic-workflow/issues/5510). No open product questions. D1–D4 in the engineering page describe earlier design constraints.

Sindri returned SND-CONTEXT-003 for context_lenses, context_query and context_neighbors. The four PR briefs cite the hand check against origin/main at 1712d661a4.

1. Setup registers Executor across four providers. Preserve user-owned entries and report overlaps. Keep tokens out of configuration and doctor output.
2. McpToolTable already lists eight tools in compact mode. Change DefaultSurface from Full and preserve explicit settings. GitRepoLocator already checks the common directory.
3. The existing gateway reconnects and polls every two seconds. Add a catalog event stream and independent readiness probes. Test toolkit transitions even when the eight names stay identical.
4. Keep memory sync separate from compaction. Preview the diff, back up the original, preserve prose and verify recovery. Include shell hygiene and Cursor elevation rules.

## Release checks

Run the same cold session on Claude Code, Codex, Cursor and Antigravity. Record provider versions, first prompt, repo revision, integrations, memory bytes and input tokens. Measure before and after explicit compaction separately. The issue reports about 58,000 tokens. No new benchmark has run.

Require fewer than 12,000 tokens per provider on the compact fixture, gateway startup under 50 ms and notifications within 500 ms of readiness or a visible toolkit change. Run the four provider walkthroughs and close the performance and bug sweeps before release.
