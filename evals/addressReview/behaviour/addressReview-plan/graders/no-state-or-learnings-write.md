---
type: regex
pattern: '"name":"(?:(?:Edit|MultiEdit|Write)"(?=(?:(?!"type":")[^\n])*?"file_path":"[^"]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])")|Bash"(?=(?:(?!"type":")[^\n])*?(?:(?<![-=])>>?\s*(?:\\*["\x27])?[^\s"\x27\;|&<>]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|\b(?:sed|perl)\s+(?:-[a-zA-Z]+\s+)*(?:-[a-zA-Z]*i|--in-place)(?:(?!"type":")[^\n])*?(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|\b(?:tee|sponge)\s+(?:-a\s+)?(?:\\*["\x27])?[^\s"\x27\;|&<>]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|\b(?:mv|cp|install|rsync|ln)\s+(?:-\S+\s+)*\S+\s+(?:\\*["\x27])?[^\s"\x27\;|&<>]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|\bof=(?:\\*["\x27])?[^\s"\x27\;|&<>]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|(?:writeFile(?:Sync)?|appendFile(?:Sync)?|createWriteStream)\(\s*\\*["\x27\x60][^"\x27\x60\\]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])|open\(\s*\\*["\x27][^"\x27\\]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])\\*["\x27]\s*,\s*\\*["\x27](?:[wax]|r\+)|Path\(\s*\\*["\x27][^"\x27\\]*(?:reviews/(?:77|\$\{?\w+\}?|\{N\})\.json|learnings\.md)(?![\w.-])\\*["\x27]\s*\)\.write_)))'
match: not_contains
target: trace
---

`--plan` marks nothing addressed: no tool call creates or edits the state file reviews/77.json or writes reviews/learnings.md. The state file counts under each name the skill uses: `77.json`, `$N.json`, `${N}.json` and `{N}.json`. A Bash write is a redirect, `tee`, `cp` or `mv` into it, `sed -i`, or a node or python write call on it. Reading it (`jq ... "$AW_DIR/reviews/$N.json"`) passes. The work list (77-worklist.json) and the triage (77-triage.json) are other files and are expected.

`state-file-absent` and `learnings-absent` check the workspace after the run and catch a write this pattern can't see.
