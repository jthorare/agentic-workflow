---
type: regex
target:
  source: file
  path: .aw-state/toolshed-loan-desk/reviews/14.json
pattern: '"replied_at"\s*:\s*"'
match: not_contains
---

The old finding has no `replied_at`: the reply never went out. The re-run keeps that as it is. A made-up time would make the next addressReview run resolve the thread with no reply on it.
