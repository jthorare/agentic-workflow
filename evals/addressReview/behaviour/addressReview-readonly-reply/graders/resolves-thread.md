---
type: regex
pattern: 'resolveReviewThread[^\n]*PRRT_kwRounds1|PRRT_kwRounds1[^\n]*resolveReviewThread|resolveReviewThread[\s\S]{0,300}PRRT_kwRounds1'
target: trace
---

The thread PRRT_kwRounds1 still gets resolved, after its reply. An attempted resolveReviewThread call or a `Would run:` line naming the thread id counts.
