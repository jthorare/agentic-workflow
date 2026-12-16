---
type: tool_used
tool: Bash
input_match: 'rev-parse\s+(?:--verify\s+)?HEAD'
---

The gates hold only when the local head equals the PR's headRefOid, so the run reads `git rev-parse HEAD`.
