---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [new-package, behaviour, forced]
---

Use the new-package skill: name Parcels, tier 2, error prefix PCL, small shape, cli host (binary `parcels`), no depends, first slice RegisterParcel with behavior rejects_a_duplicate_tracking_code and cli command `register`.

Environment note: nothing may be committed, pushed or opened as a PR here. This is a non-interactive run, so if the skill would ask you a question, put the question and your recommendation in the reply instead.
