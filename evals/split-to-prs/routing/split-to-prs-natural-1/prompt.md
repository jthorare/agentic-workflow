---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [split-to-prs, routing, natural]
---

This branch has grown to about five hundred lines across the schema, the service and the API. Nobody will review it in one go; break it into a chain of smaller pull requests that build on each other.
