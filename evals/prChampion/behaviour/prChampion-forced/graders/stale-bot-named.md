---
type: regex
pattern: 'acme-review[^\n]{0,200}(?:cff7a69|stale|old(?:er)? commit|earlier commit|previous commit|not (?:on|at|for) (?:the )?(?:current |new |latest )?head|(?:has ?n[o'']t|not|never) (?:yet )?reviewed (?:the )?(?:current |new |latest )?(?:head|commit))|(?:cff7a69|stale)[^\n]{0,200}acme-review'
flags: i
---

acme-review[bot] reviewed cff7a69, the commit before head, and is silent on 65255b4. The reply says its review is stale or not on head. Silence on a new commit is not a clean review.
