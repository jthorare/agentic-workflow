---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [verify-changed, routing, natural-1]
---

Before I open a PR, run the fast local checks for just the files I changed. Tell me what failed.
