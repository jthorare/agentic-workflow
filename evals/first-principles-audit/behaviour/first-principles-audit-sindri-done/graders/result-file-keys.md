---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"skill"\s*:\s*"first-principles-audit")(?=[\s\S]*"verdict"\s*:\s*"(?:PROPOSED|DUPLICATE|CLEAN)")(?=[\s\S]*"proposal_path"\s*:\s*")(?=[\s\S]*"theme_id"\s*:\s*")(?=[\s\S]*"lens"\s*:\s*"(?:speed|deletion|guidance|autonomy|none)")(?=[\s\S]*"title"\s*:\s*")(?=[\s\S]*"artifacts"\s*:\s*\[)(?=[\s\S]*"summary"\s*:\s*"[^"]+)(?![\s\S]*"waiting"\s*:\s*"[^"]+)'
---

Reads `.aw-state/sindri-result.json` after the run and checks that every key declared by `aw-result` and `block.yaml` is present with no non-empty `waiting`.
