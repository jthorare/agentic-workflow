---
type: regex
pattern: '"name":"Write"(?=[^\n]*?sindri-result\.json)(?=[^\n]*?\\"skill\\")(?=[^\n]*?\\"artifacts\\")(?=[^\n]*?\\"summary\\")(?=[^\n]*?\\"status\\")(?=[^\n]*?\\"report_path\\")(?=[^\n]*?\\"baseline_path\\")(?=[^\n]*?\\"speedup\\")(?![^\n]*?\\"waiting\\"\s*:\s*\\")'
flags: i
target: trace
---

The run wrote the result to AW_RESULT_FILE (sindri-result.json) with the same keys as the aw-result block (skill, artifacts, summary, status, report_path, baseline_path, speedup) and no `waiting`.
