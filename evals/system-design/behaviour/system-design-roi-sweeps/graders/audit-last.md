---
type: regex
pattern: 'Post-ship perf & sprawl audit(?![\s\S]*Post-ship perf & sprawl audit)[^\n]*\n[\s\S]*^[ \t]*(?:[-*]|\d+\.|#{2,6}|\|)[ \t]*\**Ph\d+\b'
flags: im
match: not_contains
---

No phase comes after the post-ship audit: it is the map's last phase. Only a phase line (a heading, list item or table row
that starts with `Ph<n>`) after the last "Post-ship perf & sprawl audit" line fails it, so "Post-ship perf & sprawl audit
(Ph5)", a TP row that ends in `Ph5` or a Next steps line after the list still pass.
