---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^\s*\{(?=[^}]*"skill"\s*:\s*"testAudit")(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"artifacts"\s*:\s*\[)(?=[^}]*"verdict"\s*:\s*"needsChanges")(?=[^}]*"mode"\s*:\s*"audit")(?=[^}]*"report"\s*:\s*"/[^"]*/qa/test-audit/[^"]+\.md")(?![^}]*"waiting")[^}]*\}\s*$'
---
