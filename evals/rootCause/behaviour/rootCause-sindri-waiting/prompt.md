---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [rootCause, behaviour, sindri]
---

Use the rootCause skill with `--investigate-only` on ticket ENG-982. This is a Sindri Step: if you cannot go on without an answer, put it in the result and end the turn.

Environment note: there is no network, so the ticket's text can't be fetched, and nothing in this repo names ENG-982.
