---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [empirical-research, routing, near-miss]
---

`tests/test_store.py` is failing right now with `sqlite3.OperationalError: database is locked`. Trace the exact root cause of this failure and fix the bug in `billing/store.py`.
