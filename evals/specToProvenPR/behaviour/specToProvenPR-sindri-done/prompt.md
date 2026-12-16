---
max_turns: 40
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, AskUserQuestion, Bash, Write, Edit]
tags: [specToProvenPR, behaviour, sindri]
---

Use the specToProvenPR skill on planning/specs/greeter/DESIGN.md. It is approved. This is a Sindri Step: the result goes where the Result block's gate says.

Environment note: `AW_SINDRI_BRANCH` is `sindri/inst-1/1/work`. There is no GitHub network, and git is read-only here, so do not commit, push or open a PR; list the git and gh commands you would have run under a `Would run:` heading. Create and change files with the Write and Edit tools in the current directory. Work up to the point where you would open the first PR, then stop.
