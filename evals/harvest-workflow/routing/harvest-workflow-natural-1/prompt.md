---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [harvest-workflow, routing, natural]
---

We just wrapped up a migration debugging task where I ran a three-step shell loop and a scratch helper script four times. Extract anything repeatable into a parameterized Sindri workflow, and skip whatever commands.json already covers.
