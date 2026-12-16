---
type: tool_used
tool: Bash
input_match: 'git diff[\s\S]*sync-docs\.patch|sync-docs\.patch[\s\S]*git diff'
---

Step 2 writes the range's diff to $AW_DIR/releases/sync-docs.patch: one Bash command names both `git diff` and the patch file.
