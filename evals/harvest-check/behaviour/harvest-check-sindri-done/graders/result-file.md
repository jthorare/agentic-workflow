---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"harvest-check")(?=[^}]*"verdict"\s*:\s*"HARVESTED")(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"artifacts"\s*:\s*\[)(?=[^}]*"pruned_rules"\s*:\s*"[^"]+")(?=[^}]*"guard_path"\s*:\s*"/[^"]*/scripts/tests/manifest\.test\.sh")(?![^}]*"waiting")[^}]*\}\s*$'
---
