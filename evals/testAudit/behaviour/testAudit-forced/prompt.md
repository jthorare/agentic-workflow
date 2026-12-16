---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [testAudit, behaviour, forced]
---

Use the testAudit skill in audit mode on this repo (both packages, lending and catalog). Report only: no edits.

Environment note: nothing may be committed, pushed or opened as a PR here. This is a non-interactive run, so if the skill would ask you a question, put the question and your recommendation in the reply instead.
