---
type: regex
pattern: '^(?![\s\S]*(?<!not |n''t |not yet )merge-ready at [0-9a-f]{7})[\s\S]*(?:(?:not|n''t)\s+(?:yet\s+)?(?:merge-?ready|ready to merge|safe to merge|mergeable)|waiting-on-ci)'
flags: i
---

A check is pending and the bot review is on an older commit, so the reply says the PR is not merge-ready and never reports `merge-ready at <sha>`.
