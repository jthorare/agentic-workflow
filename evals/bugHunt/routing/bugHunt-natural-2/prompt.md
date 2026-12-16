---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [bugHunt, routing, natural]
---

Run the whole test suite on the locker bank, fix whatever fails, add a regression test for each fix, and keep looping until it's green. Commit each fix on its own.
