---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"verify-changed")(?=[^}]*"verdict"\s*:\s*"FAIL")(?=[^}]*"artifacts"\s*:\s*\[\s*\])(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"checks_run"\s*:\s*"0")(?=[^}]*"failed_checks"\s*:\s*"none")(?=[^}]*"waiting"\s*:\s*"[^"]*[^"\s][^"]*")[^}]*\}\s*$'
---
