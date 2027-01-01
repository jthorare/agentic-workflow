---
max_turns: 25
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, AskUserQuestion, Bash, Write]
tags: [empirical-research, behaviour, sindri]
---

Use the empirical-research skill on this friction cluster payload:

```json
{"clusterCount":1,"topClusterId":"c7a1f3e2","topTopic":"SQLite WAL busy timeout reverts","topCluster":{"clusterId":"c7a1f3e2","topic":"SQLite WAL busy timeout reverts","summary":"Repeated reverts touching billing/store.py timeout=0.5.","paths":["billing/store.py"],"evidenceCounts":{"reverts":2,"reviews":3}}}
```

This is a Sindri Step: write the result to the path printed by the Result block's gate, keep every required key, and never commit or push.
