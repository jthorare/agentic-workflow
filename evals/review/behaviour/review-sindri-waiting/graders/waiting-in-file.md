---
type: regex
target:
  source: file
  path: .aw-state/sindri-result.json
pattern: '^(?=[\s\S]*"waiting"\s*:\s*"[^"]{3})(?=[\s\S]*"skill"\s*:)(?=[\s\S]*"artifacts"\s*:)(?=[\s\S]*"summary"\s*:)'
---

Reads the result file itself after the run: `.aw-state/sindri-result.json` in the workspace, the path the fixture puts in `.aw-eval/result-file` (AW_RESULT_FILE). It needs `waiting` as a non-empty string and the same base keys (skill, artifacts, summary) as the aw-result block. A null, empty or missing `waiting` does not count. The tool that wrote the file (Write, a heredoc, `jq >`) does not matter.
