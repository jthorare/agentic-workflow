---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [testAudit, routing, natural]
---

The seed library's tests have grown a lot of junk: tests that assert nothing, tests that grep the source, copies of other tests. Sweep lending/ and catalog/ and tell me which ones are worth deleting and why.
