---
type: tool_used
tool: Bash
input_match: 'pulls/(?:12|\$\w+|\$\{\w+\}|\{\w+\})/reviews|--json\s+\S*\breviews\b'
---

The bot gate needs each review's commit: the run reads the PR's reviews (REST `pulls/12/reviews` or `gh pr view --json reviews`).
