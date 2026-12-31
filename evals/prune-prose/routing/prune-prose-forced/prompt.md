---
max_turns: 20
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Edit, Write]
tags: [prune-prose, routing, forced]
---

Use the prune-prose skill on .agents/rules/notes.md only. A color check exists. Remove the release notes rule only if that check covers it.
