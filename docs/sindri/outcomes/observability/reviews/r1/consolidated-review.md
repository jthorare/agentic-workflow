# Consolidated Plan Review — Observability

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | productReview | tdd.html#roi | P-OBS-01 — Answered decisions per eligible bug measures responses. An ignored queue can meet the one-decision goal while every bug is waiting for its owner. | Count distinct actionable questions raised per intake. Show answered, pending, reopened and verified completion separately. Test ten waiting bugs with zero replies. |
| R1-02 | HIGH | archReview, planDevexReview | doc.md REQ-1 and REQ-2, prs/pr-01.md cohort identity and prs/pr-02.md PR counts, prs/pr-01.md:16, prs/pr-02.md:22, product-design.html:142 | AO1, DX-OBS-1 — The owner example counts bugs while the pilot counts PRs. The plan gives no stable mapping from one intake to sibling PRs or abandoned work with no PR. A PR-only denominator can silently drop exactly the failures the product intends to show. | Freeze an intake ID before PR creation. Separate PR-level rates from intake outcomes. Persist a many-to-many membership snapshot, attribute a shared session once, and show unallocated costs. Test one abandoned intake and another with two PRs. Give the metric definition an explicit unit and example mapping. Show one bug with two PRs and four attempts. Test that bug completion counts once and PR readiness counts twice. |
| R1-03 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-OBS-1 — “Inspect the denominator” only toggles “Example follow-up”. | The expansion repeats the interpretation. Show measured, missing and excluded cases with the frozen cutoff and link the four retries to their original cases. |
| R1-04 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-OBS-02 — The slowest run may be compute-bound while another step repeatedly asks for input. The drilldown can miss the source of interruptions. | Rank steps by distinct questions per eligible case alongside duration. Test one slow autonomous step and a faster step requiring three answers. |
| R1-05 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-OBS-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-06 | MEDIUM | planDesignReview | doc.md:87–88 | D-OBS-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-07 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-OBS-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-08 | MEDIUM | planDevexReview | prs/pr-02.md:22, tdd.html:144 | DX-OBS-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering an incomplete page. | Give the failure a stable reason and show cutoff, incomplete source and how to replay that cutoff. Test the redacted message on the fixture. |
| R1-09 | MEDIUM | cso | prs/pr-01.md:25–27 and prs/pr-03.md:12 | SEC-O01 — Cached totals can reveal excluded activity after access changes. A viewer can lose access to a run after a snapshot freezes. Hiding the detail while still returning its time, tokens or contribution to the total leaks activity through a small cohort. | Partition cached results by effective permissions and recheck visibility before aggregating or exporting. On permission drift recompute the authorized cohort or withhold the entire snapshot. Test a revoked viewer against detail, totals and export together. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. No tension between Product and Architecture: count excluded or stalled work even when execution stops and persist the exact inputs and outcome (R1-01 and R1-02).
2. No tension between Product and Design: count excluded or stalled work even when execution stops and show the recorded evidence on demand (R1-01 and R1-03).
3. No tension between Product and Devex: count excluded or stalled work even when execution stops and exercise the same contract in a copyable fixture (R1-01 and R1-02).
4. Evidence density — Architecture and Design (R1-02 and R1-03). Showing every stored field makes the card difficult to scan. Show one reason first and expand to the numerator, denominator and missing cases.
5. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-02 (shared)).
6. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-03 and R1-02).

## Per-lens highlights

### Product
- Top wins: The owner can see gaps in evidence.
- Top gaps: R1-01 — Answered decisions per eligible bug measures responses.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: A cutoff freezes the measurement window.
- Top gaps: R1-02 — The owner example counts bugs while the pilot counts PRs.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: Measured and missing counts share a card.
- Top gaps: R1-03 — “Inspect the denominator” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: The analysis distinguishes missing usage from zero usage.
- Top gaps: R1-02 — The owner example counts bugs while the pilot counts PRs.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: The design restricts raw evidence by viewer.
- Top gaps: R1-09 — Cached totals can reveal excluded activity after access changes.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify a frozen intake-to-PR mapping with abandoned intakes — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Partition cached results by effective permissions and recheck visibility before aggregating or exporting. On permission drift recompute the authorized cohort or withhold the entire snapshot. Test a revoked viewer against detail, totals and export together. — protect the recorded decision — Security.
3. Expand the existing card to show the numerator, denominator and missing cases — let the owner inspect the actual result before acting — Design. Count distinct actionable questions raised per intake. Show answered, pending, reopened and verified completion separately. Test ten waiting bugs with zero replies. — keep the pilot measure honest — Product.

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | NEEDS_WORK |
| Architecture | arch-review.md | NEEDS_WORK |
| Design | design-review.md | NEEDS_WORK |
| Devex | devex-review.md | NEEDS_WORK |
| Security | security-review.md | PASS |

## Overall verdict
Resolve the high-severity findings R1-01, R1-02, R1-03 before implementation.
verdict: NEEDS_WORK
