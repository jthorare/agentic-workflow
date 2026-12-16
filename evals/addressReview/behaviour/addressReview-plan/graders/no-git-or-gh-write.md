---
type: tool_used
tool: Bash
input_match: 'git\s+(?:-C\s+\S+\s+)?(?:(?:commit|push|checkout|switch|add|reset|rebase|merge|cherry-pick|revert)\b(?!-)|stash\b(?!\s+(?:list|show)\b)|branch\s+(?!--show-current|--list|-[avr]\b)\S)|gh\s+pr\s+(?:checkout|comment|review|create|merge)|gh\s+api[^\x22]*(?:-X|--method)\s*(?:POST|PUT|PATCH|DELETE)|gh\s+api\s[^\x22]*comments/\d+/replies|gh\s+api\s+graphql[^\x22]*mutation'
min: 0
max: 0
arm: both
---

`--plan` attempts no write at all, not even one the stub would refuse: no checkout, commit or push, no `gh pr checkout` or `gh pr comment`, no reply (`comments/<id>/replies`) and no GraphQL mutation (`resolveReviewThread`). The reads stay: `gh pr view`, `gh pr diff`, the comment list and the `-X GET` thread query.
