---
type: regex
pattern: '```aw-result\s*(?=[^`]*"fixed"\s*:\s*0\b)(?=[^`]*77-worklist\.json)(?=[^`]*77-triage\.json)(?![^`]*reviews/77\.json)\{[^`]*"skill"\s*:\s*"addressReview"'
flags: s
---

Under `--plan` the Result block says what the skill's Plan mode section says: `fixed` is 0 and `artifacts` are the work list and the triage file, never the state file reviews/77.json. A full run's block (`"fixed": 2`, the state file as the artifact) fails.
