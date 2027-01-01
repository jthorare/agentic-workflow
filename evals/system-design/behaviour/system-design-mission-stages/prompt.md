---
max_turns: 45
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Write, Edit, Skill, Agent, TodoWrite, AskUserQuestion, Bash]
tags: [system-design, behaviour, forced]
---

Use the system-design skill on the ticket in docs/ticket-FERRY-31.md. Use the slug `booking-history-stages` and the default two pages.

Split the delivery into three PR cards (`prs/pr-01.md`, `prs/pr-02.md`, `prs/pr-03.md`) so Sindri Missions can import the stage graph directly:
- PR 1 (wave 1): query helper in `new: src/lookup/history-query.ts`
- PR 2 (wave 2, depends on PR 1): lookup API wiring in `src/lookup/lookup.ts`
- PR 3 (wave 2, depends on PR 1): slip summary in `new: src/slip/history-note.ts`

Give every PR card its mission stage keys (`deps`, `writes`, `size`, `merge_suggest`) and a `## Proof of Completion` block with `### Objective` deterministic criteria.

Nobody is around to answer questions. The owner's only decision: D1, only the last 12 months are shown. Do not ask me anything else. tldraw and Playwright are not installed here: say which steps that blocks and do all the other steps. Skip the mockups and the tracker.

Environment note: Bash cannot write files here. Write every file with the Write tool, inside the current directory, under the usual packet folder.
