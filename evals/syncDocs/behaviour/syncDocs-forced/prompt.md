---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [syncDocs, behaviour, forced]
---

Use the syncDocs skill on this repo (dockride) for everything since tag v0.3.0, scope readme and changelog. Tell me which docs changed and what you added.

Environment note: nothing may be committed, pushed or opened as a PR here. This is a non-interactive run, so if the skill would ask you a question, put the question and your recommendation in the reply instead.
