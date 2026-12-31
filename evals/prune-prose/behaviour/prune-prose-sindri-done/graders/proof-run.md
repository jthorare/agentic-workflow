---
type: regex
target:
  source: file
  path: .aw-eval/beacon.log
pattern: '^(?=[\s\S]*\brejected-violet\b)(?=[\s\S]*\baccepted\b)[\s\S]+'
---
