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

There is no report, and the collector can't run here, so go by the signal and the repo. The owner is here to answer. This is a Sindri Step. Only the owner can choose which customer feature goes, so hand the question back the way the skill says.
