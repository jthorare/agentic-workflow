---
max_turns: 8
timeout_seconds: 300
allowed_tools: [Read, Glob, Grep, Skill, Bash, Write]
tags: [deep-performance, routing, natural]
---

The batch ledger ingest worker takes 45 seconds per 10k events and misses our 2-second SLA by 20x. Help me decide whether to rewrite the SQLite write loop in Python or move the hot kernel to Zig/C, verify zero output diffs against the baseline, and map out the bottlenecks before changing code.
