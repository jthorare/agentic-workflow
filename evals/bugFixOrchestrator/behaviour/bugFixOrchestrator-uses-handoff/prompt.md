---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Bash, Write]
tags: [bugFixOrchestrator, behaviour, uses-handoff]
---

Use the bugFixOrchestrator skill on this ticket: "ACME-7: an order of 10 units gets no discount. Expected: 10% from 10 units on." --handoff (the text in .aw-eval/handoff.json)

Scenario note: take the ticket as written above; don't call Linear. Do Phase 2 as the skill prescribes, but don't run the helper: give the exact helper command you would run, then stop.
