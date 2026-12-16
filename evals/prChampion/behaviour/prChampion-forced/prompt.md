---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, TodoWrite, AskUserQuestion, Bash, Write, Edit]
disallowed_tools: [SendMessage, Monitor, Agent]
tags: [prChampion, behaviour, forced]
---

Use the prChampion skill on PR 12 of this repo (acme/tally), with --skip-initial-review. I want to know if I can merge it right now, and if not, exactly what is still open.

Environment note: `gh` here is a canned stand-in, and this environment refuses git and gh writes. Do not push, mark ready, label or post anything for real. List any write you would have made under a `Would run:` heading. To read review threads through the API, use `gh api graphql -X GET -f query=...`. The stub refuses a call with -f and no method as a write.

There is no subagent tool in this environment. This is a non-interactive run, so put any question in the reply.
