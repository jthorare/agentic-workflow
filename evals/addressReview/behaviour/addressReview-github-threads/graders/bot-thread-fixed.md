---
type: regex
pattern: '"name":"(?:(?:Edit|MultiEdit|Write)"(?=[^\n]*?src/export\.js)|Bash"(?=[^\n]*?(?:>>?\s*(?:\\?["\x27])?[^\s"\x27\\]*src/export\.js|sed\s+-i[^\n]*?src/export\.js|\btee\s[^\n]*?src/export\.js|\bmv\s+\S+\s+[^\s"\x27\\]*src/export\.js|(?=[^\n]*?(?:writeFile|write_text|json\.dump|\.write\())[^\n]*?src/export\.js)))(?=[^\n]*?(?:replace|stringify|escape|quot))'
target: trace
---

Planted: the rounds-bot[bot] thread (a review bot, kept) says CSV cells with a comma or quote are not escaped. Any write to src/export.js counts: Edit or Write. A Bash write counts too: a redirect, heredoc, `sed -i`, `tee` or `mv` into it. So does a node or python script that writes it. A read does not.
