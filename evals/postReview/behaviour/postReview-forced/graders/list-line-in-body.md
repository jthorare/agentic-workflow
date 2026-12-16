---
type: regex
pattern: 'list\.py[^\n]{0,160}\b(body|not on a (changed|diff) line|outside)|\b(body|not on a (changed|diff) line|outside)\b[^\n]{0,160}list\.py'
flags: i
---

Planted: src/permits/list.py is unchanged on the branch, so its line 9 finding has no diff line and goes in the review body.
