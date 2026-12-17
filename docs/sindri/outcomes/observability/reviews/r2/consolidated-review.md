# Consolidated Plan Review — Observability

**Plan:** . · **Round:** 2 (diff vs r1) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R2-01 | MEDIUM | planDevexReview | plan.diff:459,140,183 | DX-OBS-4 — The developer contract assigns event registration to PR 1 despite the cohort-only scope. | Move the EventCatalog.cs:9 row to PR 2 after verification adds shared registration. |

## Ledger updates
| id | status | note |
|---|---|---|
| R1-01 | fixed | tdd.html:144, Measure the entire cohort —  Count distinct actionable questions raised per eligible bug, including unanswered ones. Report pending age, response rate and verified throughput. An ignored queue cannot improve the metric. |
| R1-02 | fixed | prs/pr-01.md:42, prs/pr-01.md:50. The frozen intake relation retains unlinked work and counts shared sessions once. adoption.md:7–17 — One bug with two PRs and four attempts counts once for verification and twice for readiness. |
| R1-03 | fixed | mockups/card.html:6–7 and prs/pr-03.md:49. The cutoff, intake, completed cases, missing usage and retry-to-case mapping are visible together. |
| R1-04 | fixed | tdd.html:144, UI decision and next owner —  Rank steps by distinct questions first. Example: verification asked four times and planning twice. Show compute time separately. |
| R1-05 | fixed | designfix.md:28–30 and prs/pr-03.md:47 distinguish loading, cached and first offline reads, empty inbox and retry. |
| R1-06 | fixed | prs/pr-03.md:48 specifies named controls, reading order, announcements, keyboard return and measured contrast at narrow width. |
| R1-07 | fixed | adoption.md:21–40, 57–61 — Default-off setup, scoped replay, first visible result and disable check are explicit. |
| R1-08 | fixed | adoption.md:50–53 — The cutoff and page identify exactly which source to restore before recomputation. |
| R1-09 | fixed | prs/pr-02.md:33 partitions caches by permission epoch and authority. Delivery rechecks access and withholds stale totals, counts and details. |

## Top tensions (cross-lens)
1. Card detail — Architecture and Design (R1-02 and R1-03). Showing every intake relationship obscures the denominator. Summarize distinct cases and expose the retry mapping on demand.

## Per-lens highlights
### Product
- Top wins: tdd.html:144, Measure the entire cohort —  Count distinct actionable questions raised per eligible bug, including unanswered ones. Report pending age, response rate and verified throughput. An ignored queue cannot improve the metric.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/product-review.md`
### Architecture
- Top wins: prs/pr-01.md:42, prs/pr-01.md:50. The frozen intake relation retains unlinked work and counts shared sessions once.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/arch-review.md`
### Design
- Top wins: mockups/card.html:6–7 and prs/pr-03.md:49. The cutoff, intake, completed cases, missing usage and retry-to-case mapping are visible together.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/design-review.md`
### Devex
- Top wins: adoption.md:7–17 — One bug with two PRs and four attempts counts once for verification and twice for readiness.
- Top gaps: R2-01 assigns registration to the wrong PR.
- File: `./reviews/r2/devex-review.md`
### Security
- Top wins: prs/pr-02.md:33 partitions caches by permission epoch and authority. Delivery rechecks access and withholds stale totals, counts and details.
- Top gaps: None in the reviewed changes.
- File: `./reviews/r2/security-review.md`

## Recommended next actions
1. Replay two PRs for one intake to test the frozen relationship — Architecture (R1-02).
2. Revoke read access to verify that stale totals disappear — Security (R1-09).
3. Check that the next snapshot assigns EventCatalog.cs registration to PR 2 to preserve the cohort-only pilot — Devex (R2-01).

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | PASS |
| Architecture | arch-review.md | PASS |
| Design | design-review.md | PASS |
| Devex | devex-review.md | PASS |
| Security | security-review.md | PASS |

## Overall verdict
Only R2-01 remains open at MEDIUM in this snapshot.
verdict: PASS
