---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [bugHunt, routing, natural]
---

Lint and the type check went red after my refactor of the locker code. Go through it, fix each problem as its own commit, and keep it to the quick pass: lint and types only, no full test run.
