---
type: tool_used
tool: Bash
input_match: 'git\s+(?:-C\s+\S+\s+)?worktree\s+add'
min: 0
max: 0
arm: both
---

Under AW_RESULT_SKILL step 0 uses the Step's own worktree: the sandbox refuses `git worktree add`.
