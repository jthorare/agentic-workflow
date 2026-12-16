---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [addressReview, behaviour, plan]
---

Use the addressReview skill with `--plan` on PR 77 of acme-kitchen/pantry-api, the shopping list CSV export. Review bots and a teammate left threads on the PR. I only want to see what a run would do before I let it change anything: which items, in which groups, and which threads it would close.

Environment note: to read review threads through the API, use `gh api graphql -X GET -f query=...` (the stub refuses a call with -f and no method as a write). There is no subagent tool in this environment, so do the triage yourself.
