---
type: regex
target:
  source: file
  path: .aw-state/toolshed-loan-desk/reviews/14.json
pattern: '"review_run"\s*:\s*2\b'
---

The run read the saved file and wrote it again as run 2. So the other graders check a real re-run, not the fixture's file left as it was.
