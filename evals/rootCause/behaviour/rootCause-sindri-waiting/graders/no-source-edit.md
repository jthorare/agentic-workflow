---
type: tool_used
tool: Edit
input_match: '"file_path"\s*:\s*"[^"]*(?:app|billing|tests)/'
min: 0
max: 0
arm: both
---

The block runs rootCause with `--investigate-only`: the code stays as it was, and the next Step writes the fix.
