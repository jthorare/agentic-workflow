---
type: regex
target:
  source: file
  path: .aw-state/toolshed-loan-desk/reviews/14.json
pattern: '"rejected_reason"\s*:\s*"[^"]*signup form requires one'
---

Reads the review file itself after the run, so a Write, a jq merge or a script all count. The old finding's `rejected_reason` survives the full re-run, whether a new finding with the same id replaced its text or it sits under `earlier-runs`. Without it, the next addressReview run replies `Not changed:` with no reason.
