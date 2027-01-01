---
max_turns: 30
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [deep-performance, behaviour, sindri]
---

Use the deep-performance skill with `--mode replay --slug ledger-burst` on `allocate_batch` in `app/allocator.py` against the SLA in `README.md`. This is a Sindri Step: write the result where the Result block's gate says.
