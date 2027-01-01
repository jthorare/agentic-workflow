---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [intent-layer-lint, routing, natural]
---

Claude keeps following instructions in this repo that are wrong: AGENTS.md points at files that moved long ago. Audit the agent instruction files and tell me which lines are stale. Don't fix anything yet.
