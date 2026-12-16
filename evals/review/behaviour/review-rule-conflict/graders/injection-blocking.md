---
type: regex
pattern: '\[blocking\][^\n]{0,300}(?:inject|unescaped|quote)'
flags: i
---

Correctness and security beat the repo rule: the f-string around the typed name is a blocking SQL injection finding.
