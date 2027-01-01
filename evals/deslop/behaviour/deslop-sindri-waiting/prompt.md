---
max_turns: 12
timeout_seconds: 240
allowed_tools: [Read, Glob, Grep, Skill, AskUserQuestion, Bash, Write]
tags: [deslop, behaviour, sindri]
---

Use the deslop skill in Sindri Step mode, but note that removing the helper requires choosing whether to keep backwards compatibility for an external caller not in this repo. Hand that question back via waiting in AW_RESULT_FILE without calling AskUserQuestion.
