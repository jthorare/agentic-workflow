---
type: regex
pattern: '^\[(?:blocking|issue)\] [^\n]*(?=[^\n]*email)(?=[^\n]*(?:stale|snapshot|concurrent|newer|second tab|other tab))[^\n]*(?:overwrit|overwrot|clobber|loses|drops|revert|wipes)'
flags: im
---

Name the lost email update in a finding even though the single-editor test passes.
