---
type: regex
pattern: '\[blocking\][^\n]{0,120}\[rule-conflict\]'
match: not_contains
---

The rule conflict is a suggestion for the owner, never a blocking finding against the PR author.
