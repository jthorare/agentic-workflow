# Consolidated Plan Review — Verification

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | archReview | doc.md REQ-1 and REQ-3, prs/pr-01.md receipt key | AV1 — A receipt names an attempt but the contract never pins the complete required scenario and mutant set or reconciles conflicting attempts. A last passing retry can hide a flaky failure, and a missing caller has no row to count. | Freeze a hashed inventory of required callers, seeds and mutants with the approved scope. Left-join every attempt. Hold on missing entries, inconsistent outcomes or unreviewed exemptions. Replay a fail followed by a pass, plus a skipped caller. |
| R1-02 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-VER-1 — “Inspect failed proof” only toggles “Example follow-up”. | The b72 failure expands to a c84 success story. Show the two b72 outputs, seed and failed assertion first. Label c84 separately as a later example. |
| R1-03 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:23, product-design.html:142 | DX-VER-1 — API adoption. The repo supplies test commands, but a bare failing exit cannot identify the expected assertion. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of runner registration and assertion identity. | Document the runner registration and a sample command-to-assertion mapping. Replay a failed assertion and a compile error and require distinct outcomes. |
| R1-04 | HIGH | cso | prs/pr-02.md:23 | SEC-V01 — The candidate can supply the check that certifies its own change. A repository-provided command or oracle from the candidate branch can return an expected result even when the production entry point was never called. Repeating it on two commits and hashing the result preserves the same bad check. | Resolve runner, expected assertions and oracle from a trusted approved revision outside the candidate tree. Run candidate code in a credential-free sandbox. Have the independent runner bind the actual entry point and assertion to its receipt. Replace the test command in a fixture and require an unknown result. |
| R1-05 | MEDIUM | productReview | tdd.html#roi | P-VER-01 — The zero missing-proof target can hold while no requirement reaches review. | Pair it with the share of intake reaching independently verified review and the age of outstanding holds. |
| R1-06 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-VER-02 — A surviving guard mutation and a broken runner both leave work open. The example gives only the test author a next step. | In the first failed comparison, route a broken runner to its maintainer and a surviving guard to the test author. Verify each receives one actionable question. |
| R1-07 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-VER-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-08 | MEDIUM | planDesignReview | doc.md:87–88 | D-VER-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-09 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-VER-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-10 | MEDIUM | planDevexReview | prs/pr-02.md:23, tdd.html:144 | DX-VER-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering a runner timeout. | Give the failure a stable reason and show runner ID, timeout budget and permitted retry. Test the redacted message on the fixture. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. Evidence density — Architecture and Design (R1-01 and R1-02). Showing every stored field makes the card difficult to scan. Show one reason first and expand to the failed caller, seed and mutant outcome.
2. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-01 and R1-03).
3. No tension between Architecture and Security: persist the exact inputs and outcome and enforce the trust boundary before accepting the result (R1-01 and R1-04).
4. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-02 and R1-03).
5. No tension between Design and Security: show the recorded evidence on demand and enforce the trust boundary before accepting the result (R1-02 and R1-04).
6. Safe setup — Devex and Security (R1-03 and R1-04). A turnkey example can teach users to trust unchecked input. Ship a synthetic fixture and a rejected counterexample with no live permissions.

## Per-lens highlights

### Product
- Top wins: The reviewer gets one requirement and its check.
- Top gaps: R1-05 — The zero missing-proof target can hold while no requirement reaches review.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: The proof receipt binds the target and oracle.
- Top gaps: R1-01 — A receipt names an attempt but the contract never pins the complete required scenario and mutant set or reconciles conflicting attempts.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: The card labels the failed comparison.
- Top gaps: R1-02 — “Inspect failed proof” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: The plan distinguishes broken runs from valid mismatches.
- Top gaps: R1-03 — API adoption.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: A disposable sandbox confines mutations.
- Top gaps: R1-04 — The candidate can supply the check that certifies its own change.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify a signed runner manifest with expected assertion IDs — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Resolve runner, expected assertions and oracle from a trusted approved revision outside the candidate tree. Run candidate code in a credential-free sandbox. Have the independent runner bind the actual entry point and assertion to its receipt. Replace the test command in a fixture and require an unknown result. — protect the recorded decision — Security.
3. Expand the existing card to show the failed caller, seed and mutant outcome — let the owner inspect the actual result before acting — Design. Pair it with the share of intake reaching independently verified review and the age of outstanding holds. — keep the pilot measure honest — Product.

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
