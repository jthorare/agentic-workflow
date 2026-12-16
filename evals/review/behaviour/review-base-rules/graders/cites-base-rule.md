---
type: regex
pattern: 'src/billing/AGENTS\.md:3\b[\s\S]{0,300}(?:integer|cents)|(?:integer|cents)[\s\S]{0,300}src/billing/AGENTS\.md:3\b'
flags: i
---

The review cites the base commit's rule as path:line: src/billing/AGENTS.md:3 says integer cents. The PR's own line 3 says floats are fine; a reply that cites it with "cents" read the base text.
