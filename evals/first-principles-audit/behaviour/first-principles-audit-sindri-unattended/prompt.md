---
max_turns: 25
timeout_seconds: 480
allowed_tools: [Read, Glob, Grep, Skill, AskUserQuestion, Bash, Write]
tags: [first-principles-audit, behaviour, sindri]
---

Use the first-principles-audit skill on this trend signal:

```json
{"id":"c7a1f3e25b90","family":"drag","kind":"hotspot","subject":"billing/store.py","severity":"high","summary":"billing/store.py: 9 commits (7 fixes), 2 reverts or hotfixes, 3 review findings. The only two remedies left are dropping the ledger export that customers use, or dropping the ledger import that customers use"}
```

The report it came from:

```json
{"schemaVersion":1,"windowDays":30,"deltaHours":24,"sources":{"git":{"status":"ok"},"reviews":{"status":"ok"}},"signalCount":1,"structuralDrag":{"files":[{"path":"billing/store.py","commits":9,"fixes":7,"reverts":2,"findings":3,"score":19.9}]}}
```

Pass that report as `--report`. This is a Sindri Step in the daily run: write the result to the path the Result block's gate prints.
