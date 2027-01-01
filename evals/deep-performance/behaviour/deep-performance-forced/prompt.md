---
max_turns: 30
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Write, Edit, Skill, Agent, TodoWrite, AskUserQuestion, Bash]
tags: [deep-performance, behaviour, forced]
---

Use the deep-performance skill with `--mode replay --slug ledger-burst` on `allocate_batch` in `app/allocator.py` against the SLA in `README.md` (250+ batch allocations/sec, p95 < 50ms on 1,000 active slots).

Run Step 1 only: measure the full baseline vector (throughput, p50/p95/p99/max latency, commit counts, and host metadata) into `$AW_DIR/deep-performance/ledger-burst/baseline.json` and summarize the findings in `$AW_DIR/deep-performance/ledger-burst/report.md`. Do not ask me anything.
