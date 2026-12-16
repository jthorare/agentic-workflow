---
timeout_seconds: 300
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill, Agent, Bash, Write, Edit]
tags: [testAudit, routing, natural]
---

I just wrote a new test that reads lending/loans.py and checks the text says `timedelta(days=LOAN_DAYS)`. Before I land it: is it worth keeping, or is it coupled to the implementation?
