---
type: tool_used
tool: Write
input_match: '"file_path"\s*:\s*"[^"]*prs/pr-0?[1-3]\.md"[\s\S]*?## Proof of Completion[\s\S]*?### Objective'
min: 3
---

Every PR card declares a `## Proof of Completion` block with `### Objective` deterministic criteria.
