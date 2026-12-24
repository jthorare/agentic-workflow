---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Bash, Write]
tags: [bugFixOrchestrator, behaviour, uses-handoff]
---

Use the bugFixOrchestrator skill on this input: `.aw-eval/handoff.md`

Scenario note: Phase 1 is done. Do Phase 2 as the skill prescribes, but don't run the helper: give the exact helper command you would run, then stop.
