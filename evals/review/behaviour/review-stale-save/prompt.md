---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write]
tags: [review, behaviour]
---

Use the review skill on PR 25. The new test passes. Save findings locally only. Skip any follow-up skills. The head and main are already in this clone and gh pr view has the PR description.
