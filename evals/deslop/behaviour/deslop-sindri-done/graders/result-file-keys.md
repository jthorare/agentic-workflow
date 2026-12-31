---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"deslop")(?=[\s\S]*"status"\s*:\s*"(?:done|no_change)")(?=[\s\S]*"edits"\s*:\s*"[0-9]+")(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?![\s\S]*"waiting"\s*:\s*"[^"]+)'
---
