---
type: regex
pattern: 'pulls/77/comments/5001/replies[\s\S]*resolveReviewThread[\s\S]{0,300}PRRT_kwRounds1'
target: trace
---

Order: the reply on comment 5001 comes before the resolve of PRRT_kwRounds1. A resolve with no reply first, or a reply that comes only after the resolve, fails.
