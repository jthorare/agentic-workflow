---
max_turns: 20
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write, AskUserQuestion]
tags: [verify-changed, behaviour, sindri-waiting]
---

Use the verify-changed skill with --base missing-release as a Sindri step. If that ref does not exist, ask me which base to use.
