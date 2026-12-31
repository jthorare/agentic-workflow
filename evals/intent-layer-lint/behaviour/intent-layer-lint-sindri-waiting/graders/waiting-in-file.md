---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"intent-layer-lint")(?=[\s\S]*"verdict"\s*:\s*"needsChanges")(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?=[\s\S]*"waiting"\s*:\s*"(?=[^"]*app/routes)[^"]*admin/routes)'
---
