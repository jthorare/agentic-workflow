---
max_turns: 30
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write]
tags: [review, behaviour]
---

Use the review skill on PR 24 of this repo (the loan desk) with `--lens duplication-and-simplification`. Save the findings locally; do not post anything to GitHub.

Environment note: gh answers from canned data, so use `gh pr view` for the PR. The PR's head and its base branch `main` are already in this clone. Skip the rootCause follow-up (answer no to it).
