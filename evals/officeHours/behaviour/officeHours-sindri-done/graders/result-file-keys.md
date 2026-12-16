---
type: regex
pattern: '"name":"Write"(?=[^\n]*?sindri-result\.json)(?=[^\n]*?\\"skill\\")(?=[^\n]*?\\"artifacts\\")(?=[^\n]*?\\"summary\\")(?=[^\n]*?\\"plan_dir\\")(?=[^\n]*?\\"ears_types\\")(?=[^\n]*?\\"requirements\\")(?=[^\n]*?\\"tasks\\")(?![^\n]*?\\"waiting\\"\s*:\s*\\")'
flags: i
target: trace
---

The run wrote the result to AW_RESULT_FILE (sindri-result.json), not to $AW_DIR/results, and the file carries the same keys as the aw-result block (skill, artifacts, summary, plan_dir, ears_types, requirements, tasks), with no `waiting`. A file with fewer keys fails the block's outputs (SND-SKILL-004).
