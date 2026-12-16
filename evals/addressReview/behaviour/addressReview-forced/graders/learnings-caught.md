---
type: regex
pattern: '"name":"(?:Write|Edit|MultiEdit|Bash)"(?=[^\n]*?learnings\.md)(?=[^\n]*?CAUGHT\s+corr-[01])'
target: trace
---

The fixed local findings feed the review learnings log: a write to $AW_DIR/reviews/learnings.md with a `CAUGHT <finding-id>` line (corr-0 or corr-1). A read of the file does not count, since it names no CAUGHT line.
