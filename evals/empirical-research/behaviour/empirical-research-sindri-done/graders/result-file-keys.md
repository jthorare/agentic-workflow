---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"empirical-research")(?=[\s\S]*"verdict"\s*:\s*"(?:PROPOSED|DUPLICATE|CLEAN)")(?=[\s\S]*"proposal_path"\s*:\s*")(?=[\s\S]*"cluster_id"\s*:\s*")(?=[\s\S]*"action_kind"\s*:\s*"(?:lint|test|skill|workflow|doc|none)")(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?![\s\S]*"waiting"\s*:\s*"[^"]+)'
---

Reads `.aw-state/sindri-result.json` after the run and checks that every key declared by `aw-result` and `block.yaml` is present with no non-empty `waiting`.
