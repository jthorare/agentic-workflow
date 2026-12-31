---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"prune-prose")(?=[^}]*"verdict"\s*:\s*"PRUNED")(?=[^}]*"artifacts"\s*:\s*\[\s*"/[^"]*/AGENTS\.md"\s*\])(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"removed_lines"\s*:\s*"1")(?=[^}]*"proof_refs"\s*:\s*"scripts/tests/beacon\.test\.sh")(?![^}]*"waiting")[^}]*\}\s*$'
---
