# Consolidated Plan Review — Composition

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | productReview | tdd.html#roi | P-CMP-01 — Manual corrections per submitted intent can reach zero if every intent fails compilation. That fails the promised reduction in owner routing work. | Track each intake through valid preview, correction, decline and first useful result. Require useful results to hold or improve before expanding. Test ten rejected intents with zero corrections. |
| R1-02 | HIGH | archReview | doc.md REQ-2 and REQ-3, prs/pr-01.md typed plan and prs/pr-02.md child call | AP1 — The compiler pins child contracts but leaves the worst-case cost calculation and reservation owner undefined. Two parallel children can independently fit the same remaining parent allowance. | Define checked bounds for branch maximum, parallel sum, loop cardinality, retries and nested calls. Reserve once before dispatch using the parent run, node, item and revision. Reject overflow or missing bounds. Test two 6-unit children under a 10-unit limit and crash replay. |
| R1-03 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-COM-1 — “Inspect execution plan” only toggles “Example follow-up”. | The expansion describes permission rules but shows no typed edge. Show source, destination, expected type and the missing publish grant. Distinguish preview from authorization. |
| R1-04 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:16,22, product-design.html:142 | DX-COM-1 — API adoption. The parent sees a mismatched field but the author lacks a reproducible example of a rejected typed call. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of child schema pinning. | Show a minimal child signature and caller binding, an incompatible input and the corrected validation output. Verify the rejected draft starts zero runs. |
| R1-05 | HIGH | cso | prs/pr-02.md:17–19 and prs/pr-01.md:27 | SEC-W01 — A typed string can still carry an untrusted expression. A child result or external ticket can supply a valid string containing workflow reference syntax. Rendering it as a second template could resolve a different upstream field inside an approved operation. Schema checks alone do not distinguish data from references. | Parse references exclusively from reviewed graph definitions. Bind incoming values once as literal data, preserve the untrusted marker through child returns and fence prompt inputs. Test a string containing a reference to a private output. No additional field may resolve. |
| R1-06 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-CMP-02 — The edited revision invalidates approval but the owner must rediscover which permissions changed. | Show the added effect, destination and budget change beside renewed consent. Exercise an edit that adds push access. |
| R1-07 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-COM-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-08 | MEDIUM | planDesignReview | doc.md:87–88 | D-COM-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-09 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-COM-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-10 | MEDIUM | planDevexReview | prs/pr-02.md:16,22, tdd.html:144 | DX-COM-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering a changed child schema. | Give the failure a stable reason and show step path, expected and received types, and how to repin. Test the redacted message on the fixture. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. No tension between Product and Architecture: count excluded or stalled work even when execution stops and persist the exact inputs and outcome (R1-01 and R1-02).
2. No tension between Product and Design: count excluded or stalled work even when execution stops and show the recorded evidence on demand (R1-01 and R1-03).
3. No tension between Product and Devex: count excluded or stalled work even when execution stops and exercise the same contract in a copyable fixture (R1-01 and R1-04).
4. No tension between Product and Security: count excluded or stalled work even when execution stops and enforce the trust boundary before accepting the result (R1-01 and R1-05).
5. Evidence density — Architecture and Design (R1-02 and R1-03). Showing every stored field makes the card difficult to scan. Show one reason first and expand to the proposed steps, their targets and aggregate cost.
6. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-02 and R1-04).
7. No tension between Architecture and Security: persist the exact inputs and outcome and enforce the trust boundary before accepting the result (R1-02 and R1-05).
8. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-03 and R1-04).
9. No tension between Design and Security: show the recorded evidence on demand and enforce the trust boundary before accepting the result (R1-03 and R1-05).
10. Safe setup — Devex and Security (R1-04 and R1-05). A turnkey example can teach users to trust unchecked input. Ship a synthetic fixture and a rejected counterexample with no live permissions.

## Per-lens highlights

### Product
- Top wins: The owner reviews a plan before executing it.
- Top gaps: R1-01 — Manual corrections per submitted intent can reach zero if every intent fails compilation.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: Pinned revisions make child retries reproducible.
- Top gaps: R1-02 — The compiler pins child contracts but leaves the worst-case cost calculation and reservation owner undefined.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: The inspection action stays on the parent card.
- Top gaps: R1-03 — “Inspect execution plan” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: Type mismatches can stop execution before dispatch.
- Top gaps: R1-04 — API adoption.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: Child permissions stay separate.
- Top gaps: R1-05 — A typed string can still carry an untrusted expression.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify a bounded, versioned child contract with a literal-data test — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Parse references exclusively from reviewed graph definitions. Bind incoming values once as literal data, preserve the untrusted marker through child returns and fence prompt inputs. Test a string containing a reference to a private output. No additional field may resolve. — protect the recorded decision — Security.
3. Expand the existing card to show the proposed steps, their targets and aggregate cost — let the owner inspect the actual result before acting — Design. Track each intake through valid preview, correction, decline and first useful result. Require useful results to hold or improve before expanding. Test ten rejected intents with zero corrections. — keep the pilot measure honest — Product.

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | NEEDS_WORK |
| Architecture | arch-review.md | NEEDS_WORK |
| Design | design-review.md | NEEDS_WORK |
| Devex | devex-review.md | NEEDS_WORK |
| Security | security-review.md | NEEDS_WORK |

## Overall verdict
Resolve the high-severity findings R1-01, R1-02, R1-03, R1-04, R1-05 before implementation.
verdict: NEEDS_WORK
