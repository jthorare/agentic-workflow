---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"intent-layer-lint")(?=[\s\S]*"verdict"\s*:\s*"needsChanges")(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?=[\s\S]*"errors"\s*:\s*[1-9])(?=[\s\S]*"advice"\s*:\s*[0-9])(?![\s\S]*"waiting")'
---
