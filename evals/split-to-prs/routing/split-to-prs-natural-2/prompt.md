---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [split-to-prs, routing, natural]
---

Take my big feature branch and make a stack of PRs, bottom layer first, each one opened against the one below, so reviewers can go through them one at a time.
