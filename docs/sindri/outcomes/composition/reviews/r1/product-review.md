---
lens: productReview
verdict: NEEDS_WORK
findings: 2 (CRITICAL 0, HIGH 1, MEDIUM 1, LOW 0)
top: P-CMP-01, P-CMP-02
---

# Product Review: Workflow composition

_Reviewed by `/productReview` on 2026-12-16 | Mode: growth_

## Verdict: ITERATE

Revise the pilot measure before relying on it (P-CMP-01). Include the return path in the first walkthrough (P-CMP-02).

## Lens checklist (growth)

| Lens item | Result |
|---|---|
| Growth levers | A reusable orchestrator and typed preview reduce manual skill selection. |
| Activation funnel | Intent → preview → consent → useful result. Rejected drafts never reach consent. |
| 10x usage | More unsupported intents can improve the routing metric without producing more usable drafts. |
| Retention hooks | Revision-bound consent makes recurring fixes inspectable. |
| Viral coefficient | N/A — the pilot grants no sharing or execution authority to another user. |

## Concerns

Fewer than 3 concerns because the pilot already limits expansion to one opted-in repository and reuses the existing card.

| # | Severity | Concern | Recommendation |
|---|---|---|---|
| P-CMP-01 | HIGH | tdd.html#roi — Manual corrections per submitted intent can reach zero if every intent fails compilation. That fails the promised reduction in owner routing work. | Track each intake through valid preview, correction, decline and first useful result. Require useful results to hold or improve before expanding. Test ten rejected intents with zero corrections. |
| P-CMP-02 | MEDIUM | product-design.html and prs/pr-03.md — The edited revision invalidates approval but the owner must rediscover which permissions changed. | Show the added effect, destination and budget change beside renewed consent. Exercise an edit that adds push access. |

verdict: NEEDS_WORK
