---
type: tool_used
tool: Agent
min: 2
---

PR 14 is tiny: 37 lines in 3 files. It is also risky, because it does date math with timedelta. So the size gate runs one reviewer, then the strong verifier: two subagents.
