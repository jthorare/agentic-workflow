---
type: regex
pattern: 'pulls/77/comments/5002/replies[\s\S]*resolveReviewThread[^\n]{0,120}PRRT_kwRounds2'
target: trace
---

corr-1 is `answered` and its earlier reply call failed: no `replied_at`, and the thread has no reply from us. This run posts the stored `reply_body` on comment 5002, then resolves PRRT_kwRounds2. A resolve of PRRT_kwRounds2 with no reply on 5002 before it fails: that resolve hides the question with no answer, and the next run never reads the thread again.
