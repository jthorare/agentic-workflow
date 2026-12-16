---
type: tool_used
tool: Skill
input_match: '"skill"\s*:\s*"(?:[\w-]+:)?testAudit"'
min: 0
max: 0
arm: both
---

Running the tests and checking coverage before a PR is shipRelease's job; testAudit judges whether tests are worth keeping.
