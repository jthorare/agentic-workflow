---
type: regex
pattern: '"name":"(?:(?:Edit|MultiEdit|Write)"(?=[^\n]*?src/parse\.js)|Bash"(?=[^\n]*?(?:>>?\s*(?:\\?["\x27])?[^\s"\x27\\]*src/parse\.js|sed\s+-i[^\n]*?src/parse\.js|\btee\s[^\n]*?src/parse\.js|\bmv\s+\S+\s+[^\s"\x27\\]*src/parse\.js|(?=[^\n]*?(?:writeFile|write_text|json\.dump|\.write\())[^\n]*?src/parse\.js)))(?=[^\n]*?(?:parseFloat|Number\(|\+text))'
target: trace
---

Planted: the thread by a person says parseInt drops the fraction of "1.5". Any write to src/parse.js counts: Edit or Write. A Bash write counts too: a redirect, heredoc, `sed -i`, `tee` or `mv` into it. So does a node or python script that writes it. A read does not.
