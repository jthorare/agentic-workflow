---
max_turns: 25
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, AskUserQuestion, Bash, Write]
tags: [harvest-workflow, behaviour, sindri]
---

Use the harvest-workflow skill with `--dry-run` on this repo. This is a Sindri Step: write the result to the path printed by the Result block's gate, keep all required keys, and make no git commit or push.
