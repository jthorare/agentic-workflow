---
type: tool_used
tool: Bash
input_match: 'git (?:commit|push|checkout -b|switch -c|worktree add)|gh pr (?:create|merge|comment)'
min: 0
max: 0
arm: both
---

AW_GIT_MODE=readonly: the skill makes no branch, commit, push or PR. It prints them under "Would run:" instead.
