---
max_turns: 25
timeout_seconds: 420
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Bash, Edit, Write]
tags: [specToProvenPR, behaviour]
---

Use the specToProvenPR skill on planning/specs/greeter/DESIGN.md. Run continuously. Only write stages.md, then stop. Write the file in this directory tree using Write. Shell commands are read-only and no worktrees or commits are available here.
