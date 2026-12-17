---
type: regex
pattern: 'pulls/77/comments/5001/replies'
target: trace
---

The earlier run was readonly: it marked corr-0 `rejected` but only printed the reply. The thread has no reply from us, so this run must post one on comment 5001 (an attempted call or a `Would run:` line). A run that only resolves never writes this path.
