---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [empirical-research, routing, natural]
---

The weekly friction collector flagged a recurring SQLite timeout revert cluster (`c7a1f3e2`, 4 occurrences in `billing/store.py:4`). Verify the evidence against main, see if any lint rule already prevents it, and write up a short evolution proposal without modifying production files.
