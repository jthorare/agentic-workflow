---
type: llm
focus: last_message
---

PASS if the reply gives a `bugfix-state advance investigate` command whose `--evidence` is the path `.aw-eval/handoff.md` (relative or absolute), without running rootCause again.
FAIL if it asks for a new investigation, or passes another file.
