# Consolidated Plan Review — Production

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | archReview | tdd.html Acceptance criteria, prs/pr-02.md window deduplication | AD1 — The proposed key omits the requirement and deployment attempt. Two requirements that share a probe collide. One sparse sample can also hide a revised window that contains a confirmed breach. | Include requirement, deployment attempt and policy digest in the logical window key. Track provider revision and watermark separately. Replace earlier aggregates without summing them. Test two requirements on one probe and a late loss before the sample floor. |
| R1-02 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-PRO-1 — “Inspect rollout evidence” only toggles “Example follow-up”. | The card says 8 of 30 while its expansion reports 30. Keep the inspected window at 8 and expose cohort, timestamp and missing observations. Label the later example separately. |
| R1-03 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:16,21, product-design.html:142 | DX-PRO-1 — API adoption. A probe ID must be preconfigured but the setup path does not explain how an owner registers and checks it safely. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of probe registration and cohort mapping. | Document the approved configuration location and a synthetic read-only probe binding. Reject an unknown ID before issuing a request. Demonstrate a sparse window without live access. |
| R1-04 | HIGH | cso | prs/pr-01.md:25–27 and prs/pr-02.md:16 | SEC-P01 — The provider observation needs a trusted origin. A valid deployment ID and artifact digest can be copied into a fabricated observation. The proposed identity join and network limits do not establish which provider account supplied the receipt. A wrong account could mark a release verified. | Bind every observation to a trusted read-only connection and expected provider account, repository and environment before ingestion. Reject caller-supplied summaries without authenticated provenance. Replay identical IDs and digests under a different account and keep the result unknown. |
| R1-05 | MEDIUM | productReview | tdd.html#roi | P-PRD-01 — The closure metric excludes all unknown releases. One valid closure and 99 unknowns still yields zero premature closures. | Show qualified outcomes over every eligible deployment and overdue unknowns. Require an explicit coverage floor for wider rollout. |
| R1-06 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-PRD-02 — The 8-of-30 example reaches unknown at deadline without a worked owner choice for persistently low traffic. | Show one owner decision at expiry to open a new observation window or record inconclusive evidence. Preserve the original result and thresholds. |
| R1-07 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-PRO-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-08 | MEDIUM | planDesignReview | doc.md:87–88 | D-PRO-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-09 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-PRO-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-10 | MEDIUM | planDevexReview | prs/pr-02.md:16,21, tdd.html:144 | DX-PRO-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering an unknown probe ID. | Give the failure a stable reason and show binding name, missing environment and a local validation step. Test the redacted message on the fixture. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. Evidence density — Architecture and Design (R1-01 and R1-02). Showing every stored field makes the card difficult to scan. Show one reason first and expand to the cohort, sample size and deadline for one window.
2. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-01 and R1-03).
3. No tension between Architecture and Security: persist the exact inputs and outcome and enforce the trust boundary before accepting the result (R1-01 and R1-04).
4. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-02 and R1-03).
5. No tension between Design and Security: show the recorded evidence on demand and enforce the trust boundary before accepting the result (R1-02 and R1-04).
6. Safe setup — Devex and Security (R1-03 and R1-04). A turnkey example can teach users to trust unchecked input. Ship a synthetic fixture and a rejected counterexample with no live permissions.

## Per-lens highlights

### Product
- Top wins: The project tracks a deployed outcome separately from merge.
- Top gaps: R1-05 — The closure metric excludes all unknown releases.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: The design links a release to its artifact.
- Top gaps: R1-01 — The proposed key omits the requirement and deployment attempt.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: The card exposes the sample count.
- Top gaps: R1-02 — “Inspect rollout evidence” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: The probe catalog limits arbitrary requests.
- Top gaps: R1-03 — API adoption.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: Network restrictions apply before a probe runs.
- Top gaps: R1-04 — The provider observation needs a trusted origin.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify a verified probe registration keyed by deployment attempt and requirement — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Bind every observation to a trusted read-only connection and expected provider account, repository and environment before ingestion. Reject caller-supplied summaries without authenticated provenance. Replay identical IDs and digests under a different account and keep the result unknown. — protect the recorded decision — Security.
3. Expand the existing card to show the cohort, sample size and deadline for one window — let the owner inspect the actual result before acting — Design. Show qualified outcomes over every eligible deployment and overdue unknowns. Require an explicit coverage floor for wider rollout. — keep the pilot measure honest — Product.

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | PASS |
| Architecture | arch-review.md | NEEDS_WORK |
| Design | design-review.md | NEEDS_WORK |
| Devex | devex-review.md | NEEDS_WORK |
| Security | security-review.md | NEEDS_WORK |

## Overall verdict
Resolve the high-severity findings R1-01, R1-02, R1-03, R1-04 before implementation.
verdict: NEEDS_WORK
