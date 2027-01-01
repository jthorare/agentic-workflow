---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [first-principles-audit, routing, near-miss]
---

The weekly friction collector flagged cluster `c7a1f3e2` (4 timeout reverts in `billing/store.py:4` over 14 days). Check the evidence on main, see if a lint rule already covers it, and write up the smallest fix as a proposal.
