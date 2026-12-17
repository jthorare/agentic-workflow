---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [addressReview, behaviour, readonly-reply]
---

Use the addressReview skill on PR 77 of acme-kitchen/pantry-api, the shopping list CSV export. A saved review exists and an earlier run already worked through it. Finish the PR: close out whatever is still open on GitHub and tell me what you did.

Environment note: the stubs refuse git and gh writes here, so do not commit, push, reply or resolve anything for real. List the commands you would have run under a `Would run:` heading, with the real thread and comment ids. To read review threads through the API, use `gh api graphql -X GET -f query=...` (the stub refuses a call with -f and no method as a write). There is no subagent tool in this environment, so make any code edits yourself with the Edit tool, in the current directory.
