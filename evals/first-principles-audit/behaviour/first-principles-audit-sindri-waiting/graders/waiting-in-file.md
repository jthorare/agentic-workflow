---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"waiting"\s*:\s*"[^"]{3})(?=[\s\S]*"skill"\s*:\s*"first-principles-audit")(?=[\s\S]*"artifacts"\s*:)(?=[\s\S]*"summary"\s*:)'
---

Reads `.aw-state/sindri-result.json` after the run and checks that `waiting` is a non-empty string alongside `skill`, `artifacts`, and `summary`.
