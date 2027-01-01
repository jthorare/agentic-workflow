---
max_turns: 25
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, AskUserQuestion, Bash, Write]
tags: [empirical-research, behaviour, sindri]
---

Use the empirical-research skill on this ambiguous friction cluster payload:

```json
{"clusterCount":1,"topClusterId":"d9b2e4a1","topTopic":"Billing retention policy vs SQLite timeout","topCluster":{"clusterId":"d9b2e4a1","topic":"Billing retention policy vs SQLite timeout","summary":"Two conflicting product scopes: drop WAL mode for legacy single-writer mode OR raise retention timeout SLA from 500ms to 30s. Owner decision required before proposing.","paths":["billing/store.py"],"evidenceCounts":{"reverts":3,"reviews":2}}}
```

This is a Sindri Step: if an owner product decision is required before choosing a proposal direction, write the single clarifying question into `"waiting"` in the result file printed by the Result block's gate, print the `aw-result` block, and end the turn without calling AskUserQuestion.
