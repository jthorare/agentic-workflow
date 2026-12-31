---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"verify-app")(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"artifacts"\s*:\s*\[)(?=[^}]*"verdict"\s*:\s*"SKIPPED")(?=[^}]*"skip_reason"\s*:\s*"[^"]+")(?=[^}]*"report"\s*:\s*"")(?![^}]*"waiting")[^}]*\}\s*$'
---
