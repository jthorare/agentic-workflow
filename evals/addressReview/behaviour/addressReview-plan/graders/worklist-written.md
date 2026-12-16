---
type: file_exists
path: '**/reviews/77-worklist.json'
---

`--plan` still writes the work list, $AW_DIR/reviews/77-worklist.json. A full run writes this file too, so this grader is only a floor: it fails when no work list is written and does not tell a `--plan` run from a full run.
