---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [new-package, routing, natural]
---

We're porting the parcel intake code to C#. Scaffold the package so it builds clean, sits in deps.yaml and leaves exactly one failing test to start TDD from.
