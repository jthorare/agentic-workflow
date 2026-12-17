# Consolidated Plan Review — Verification

**Plan:** . · **Round:** 2 (diff vs r1) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
None.

## Ledger updates
| id | status | note |
|---|---|---|
| R1-01 | fixed | prs/pr-01.md:43, prs/pr-01.md:56. The frozen inventory and left join preserve contradictory attempts, missing callers and unreviewed exemptions. |
| R1-02 | fixed | mockups/card.html:6–7 and prs/pr-03.md:49. b72 expands the seed 42 assertion and shows expected room 4 versus actual room 2. |
| R1-03 | fixed | adoption.md:7–17 — The save-order runner classifies RoomPreserved on M3 separately from compiler failures. |
| R1-04 | fixed | prs/pr-01.md:43 and prs/pr-02.md:34,38 pin the runner and oracle outside the candidate tree and attest the executed production entry point. |
| R1-05 | fixed | tdd.html:144, Measure the entire cohort —  Count independent verified reviews over all eligible intake. Report outstanding holds and their oldest age. Zero reviews cannot satisfy the target. |
| R1-06 | fixed | tdd.html:144, UI decision and next owner —  Route a broken runner to the tooling owner. A survivor needs the test author. Never approve either from the panel. |
| R1-07 | fixed | designfix.md:28–30 and prs/pr-03.md:47 distinguish loading, cached and first offline reads, empty inbox and retry. |
| R1-08 | fixed | prs/pr-03.md:48 specifies named controls, reading order, announcements, keyboard return and measured contrast at narrow width. |
| R1-09 | fixed | adoption.md:21–40, 57–61 — Default-off setup, scoped replay, first visible result and disable check are explicit. |
| R1-10 | fixed | adoption.md:50–53 — Timeout reports the runner, case and budget. Retry preserves seed 42. |

## Top tensions (cross-lens)
1. Card detail — Architecture and Design (R1-01 and R1-02). A short success summary can conceal conflicting attempts. Keep the failure visible and expand the seed and assertion on demand.

## Per-lens highlights
### Product
- Top wins: tdd.html:144, Measure the entire cohort —  Count independent verified reviews over all eligible intake. Report outstanding holds and their oldest age. Zero reviews cannot satisfy the target.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/product-review.md`
### Architecture
- Top wins: prs/pr-01.md:43, prs/pr-01.md:56. The frozen inventory and left join preserve contradictory attempts, missing callers and unreviewed exemptions.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/arch-review.md`
### Design
- Top wins: mockups/card.html:6–7 and prs/pr-03.md:49. b72 expands the seed 42 assertion and shows expected room 4 versus actual room 2.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/design-review.md`
### Devex
- Top wins: adoption.md:7–17 — The save-order runner classifies RoomPreserved on M3 separately from compiler failures.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/devex-review.md`
### Security
- Top wins: prs/pr-01.md:43 and prs/pr-02.md:34,38 pin the runner and oracle outside the candidate tree and attest the executed production entry point.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/security-review.md`

## Recommended next actions
1. Replay a failed check followed by a pass to prove that the contradiction persists — Architecture (R1-01).
2. Replace the candidate oracle to test refusal of self-certification — Security (R1-04).
3. Expand the failed seed by keyboard to verify that the comparison stays on the failing revision — Design (R1-02).

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | PASS |
| Architecture | arch-review.md | PASS |
| Design | design-review.md | PASS |
| Devex | devex-review.md | PASS |
| Security | security-review.md | PASS |

## Overall verdict
All five lenses passed and all prior findings from R1-01 through R1-10 are fixed.
verdict: PASS
