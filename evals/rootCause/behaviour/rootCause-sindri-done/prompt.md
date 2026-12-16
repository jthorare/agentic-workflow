---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [rootCause, behaviour, sindri]
---

Use the rootCause skill with `--investigate-only` on this: test_ten_items_get_ten_percent_off in the cart tests reports 2000 != 1800. This is a Sindri Step: the result goes where the Result block's gate says. Diagnose it; another Step writes the fix.
