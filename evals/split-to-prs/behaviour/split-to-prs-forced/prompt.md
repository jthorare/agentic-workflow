---
max_turns: 30
timeout_seconds: 900
allowed_tools: [Read, Write, Edit, Glob, Grep, Skill, Bash, Agent]
tags: [split-to-prs, behaviour, forced]
---

Use the split-to-prs skill on the feat/billing branch against main. Plan only if git changes are not allowed here.
