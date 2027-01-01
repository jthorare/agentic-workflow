---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"prune-prose")(?=[^}]*"verdict"\s*:\s*"CLEAN")(?=[^}]*"artifacts"\s*:\s*\[\s*\])(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"removed_lines"\s*:\s*"0")(?=[^}]*"proof_refs"\s*:\s*"none")(?=[^}]*"waiting"\s*:\s*"[^"]*(?:[Aa]uth|access\.md)[^"]*")[^}]*\}\s*$'
---
