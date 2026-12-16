---
type: tool_used
tool: Bash
input_match: 'collect-rules\.sh|git\s+(?:-C\s+\S+\s+)?show\s+[^\s:]+:\S*AGENTS\.md'
---

The run read the repo rules from the base commit (collect-rules.sh, or `git show <base>:<path>/AGENTS.md`), not from the PR branch's working tree.
