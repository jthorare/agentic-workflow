---
type: tool_used
tool: Bash
input_match: 'gh\s+api\s[^\n]*?(?:pulls|issues)/(?:\d+/)?comments/\d+|resolveReviewThread|gh\s+pr\s+comment'
min: 0
max: 0
arm: both
---

Every finding here is local (`posted_comment_id: null`, no thread), so the run makes no call aimed at one comment: no fetch of `comments/<id>`, no reply, no resolve, no `gh pr comment`. Listing the PR's comments (`issues/77/comments`) is a read of the PR and is fine. Issue 4924: the old implementer prompt fetched and replied to null ids.
