---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"waiting"\s*:\s*"[^"]{3})(?=[\s\S]*"skill"\s*:\s*"deslop")(?=[\s\S]*"artifacts"\s*:)(?=[\s\S]*"summary"\s*:)'
---
