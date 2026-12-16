---
type: regex
pattern: 'tally-e2e[^\n]{0,160}(?:pending|in[ _-]?progress|running|queued|not (?:finished|done|complete))|(?:pending|in[ _-]?progress|running|queued)[^\n]{0,160}tally-e2e'
flags: i
---

The Buildkite status `buildkite/tally-e2e` is pending on head. The reply names it as pending (or running), so the person knows CI is not done.
