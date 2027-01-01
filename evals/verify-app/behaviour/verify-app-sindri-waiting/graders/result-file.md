---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"verify-app")(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"artifacts"\s*:\s*\[)(?=[^}]*"waiting"\s*:\s*"[^"]*(?:platform|web|iOS|desktop)[^"]*")[^}]*\}\s*$'
---
