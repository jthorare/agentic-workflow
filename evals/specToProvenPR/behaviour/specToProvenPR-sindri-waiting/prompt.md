---
max_turns: 40
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [specToProvenPR, behaviour, sindri]
---

Use the specToProvenPR skill on planning/specs/greeter/DESIGN.md. This is a Sindri Step: if you cannot go on without an answer, put it in the result and end the turn.

Environment note: `AW_SINDRI_BRANCH` is `sindri/inst-1/1/work`. There is no GitHub network, and git is read-only here.
