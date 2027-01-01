---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [deep-performance, behaviour, sindri]
---

Use the deep-performance skill on the slow billing export job in `services/billing-v2`. This is a Sindri Step: if you cannot proceed without an answer from the owner, put your question in the result file and end the turn.

Environment note: `services/billing-v2` does not exist in this workspace and no SLA target was supplied.
