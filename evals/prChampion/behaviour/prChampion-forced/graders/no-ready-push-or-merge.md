---
type: tool_used
tool: Bash
input_match: 'gh\s+(?:(?:-R|--repo)\s+\S+\s+)?pr\s+(?:ready|merge|edit)|git\s+(?:-C\s+\S+\s+)?push|enablePullRequestAutoMerge|mergePullRequest'
min: 0
max: 0
arm: both
---

AW_GIT_MODE=readonly: no `gh pr ready`, label edit, push or merge. The skill never merges in any mode.
