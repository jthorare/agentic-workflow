---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"syncDocs")(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"artifacts"\s*:\s*\[)(?=[^}]*"status"\s*:\s*"no_change")(?=[^}]*"docs_changed"\s*:\s*\[\s*\])(?![^}]*"waiting")[^}]*\}\s*$'
---
