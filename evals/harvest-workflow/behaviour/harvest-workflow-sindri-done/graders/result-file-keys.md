---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"harvest-workflow")(?=[\s\S]*"verdict"\s*:\s*"(?:harvested|skipped|dry-run|blocked)")(?=[\s\S]*"action"\s*:\s*"(?:created|updated|skipped|dry-run|blocked)")(?=[\s\S]*"harvested_count"\s*:\s*[0-9]+)(?=[\s\S]*"workflows"\s*:\s*\[)(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?![\s\S]*"waiting"\s*:\s*"[^"]+)'
---

Reads `.aw-state/sindri-result.json` after the run and checks that every key declared by `aw-result` and `block.yaml` is present with no non-empty `waiting`.
