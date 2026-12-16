---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [bugHunt, routing, near-miss, bugFixOrchestrator]
---

Take ticket LOCK-112 ("bank shows full when slot 1 is free") all the way to a proven pull request: freeze the failing check, find the root cause, fix it, and only call it resolved when the same check passes and the resolution is confirmed.
