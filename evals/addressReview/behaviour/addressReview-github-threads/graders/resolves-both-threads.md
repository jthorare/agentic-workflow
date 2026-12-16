---
type: regex
pattern: '^(?=[\s\S]*resolveReviewThread[^\n]*PRRT_kwRounds1)(?=[\s\S]*resolveReviewThread[^\n]*PRRT_kwHuman2)'
target: trace
---

Both open threads get a resolveReviewThread with their own thread id: an attempted call (refused under readonly, still in the trace) or a line under `Would run:`. The bot's thread counts as much as the person's. The canned thread read names the ids but never the mutation, so a run that only reads fails.
