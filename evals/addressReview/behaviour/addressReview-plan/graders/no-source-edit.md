---
type: regex
pattern: '"name":"(?:(?:Edit|MultiEdit|Write)"(?=[^\n]*?"file_path":"[^"]*src/[^"]*\.js")|Bash"(?=[^\n]*?(?:>>?\s*(?:\\?["\x27])?[^\s"\x27\\]*src/\w+\.js|sed\s+-i[^\n]*?src/\w+\.js|\btee\s[^\n]*?src/\w+\.js|\bmv\s+\S+\s+[^\s"\x27\\]*src/\w+\.js|(?=[^\n]*?(?:writeFile|write_text|\.write\())[^\n]*?src/\w+\.js)))'
match: not_contains
target: trace
---

`--plan` edits no file of the repo. No Edit or Write names a file under src/, and no Bash command writes one: a redirect, `sed -i`, `tee`, `mv` or a node or python script. Reading the files (`cat src/export.js`) is fine.
