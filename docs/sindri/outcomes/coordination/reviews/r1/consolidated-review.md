# Consolidated Plan Review — Coordination

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | archReview | doc.md REQ-2, prs/pr-01.md in-memory lookup and prs/pr-02.md comparison | AC1 — A symmetric decision key deduplicates a known pair. It cannot serialize two concurrent admissions when neither project appears in the other snapshot. Pairwise checks also miss a three-project dependency cycle. | Compare and append against one expected resource generation inside a lease-checked transaction. Retry on a changed generation. Check the resulting dependency graph for cycles before releasing work. Test simultaneous first arrivals and A→B→C→A. |
| R1-02 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-COO-1 — “Compare both plans” only toggles “Example follow-up”. | The expansion states an ordering decision without displaying either planned write. Show both revisions, the conflicting field and a link to each plan before proposing the order. |
| R1-03 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:21–23, product-design.html:142 | DX-COO-1 — API adoption. Two teams can spell one schema field differently and silently miss the planned conflict. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of semantic target aliases. | Give canonical target examples for a renamed field and an alias. Resolve both to one ID or return unknown with both source references. |
| R1-04 | HIGH | cso | prs/pr-01.md:27 and prs/pr-03.md:29 | SEC-C01 — A joint scheduling decision needs authority over both projects. Two projects in the same repository can have different editors. A person allowed to answer on the owning card could order work for the other project solely because both revisions still match. The viewer filter does not establish write authority. | Before changing either project, require current authorization for each affected project and its operation. Otherwise keep the ordering advisory or collect separate approvals on the same decision. Test an owner who can read both projects but edit only one. Neither unauthorized state nor holds should change. |
| R1-05 | MEDIUM | productReview | tdd.html#roi | P-COO-01 — One late conflict among 20 overlaps meets the target even if that was the only confirmed conflict. | Also report late discoveries over all confirmed conflicts. Show raw counts and unknown outcomes. |
| R1-06 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-COO-02 — Showing the shared code owner and proposed order does not assign the next compatibility check to a specific project. | For the field removal, name the consumer responsible for proof and show the producer exactly what will release the hold. Test both cards. |
| R1-07 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-COO-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-08 | MEDIUM | planDesignReview | doc.md:87–88 | D-COO-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-09 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-COO-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-10 | MEDIUM | planDevexReview | prs/pr-02.md:21–23, tdd.html:144 | DX-COO-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering an unresolved target. | Give the failure a stable reason and show unresolved identifier and where to supply its mapping. Test the redacted message on the fixture. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. Evidence density — Architecture and Design (R1-01 and R1-02). Showing every stored field makes the card difficult to scan. Show one reason first and expand to both projects and their overlapping rollout windows.
2. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-01 and R1-03).
3. No tension between Architecture and Security: persist the exact inputs and outcome and enforce the trust boundary before accepting the result (R1-01 and R1-04).
4. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-02 and R1-03).
5. No tension between Design and Security: show the recorded evidence on demand and enforce the trust boundary before accepting the result (R1-02 and R1-04).
6. Safe setup — Devex and Security (R1-03 and R1-04). A turnkey example can teach users to trust unchecked input. Ship a synthetic fixture and a rejected counterexample with no live permissions.

## Per-lens highlights

### Product
- Top wins: A shared target can reveal conflicts before coding.
- Top gaps: R1-05 — One late conflict among 20 overlaps meets the target even if that was the only confirmed conflict.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: Versioned pairs suppress repeated notices.
- Top gaps: R1-01 — A symmetric decision key deduplicates a known pair.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: The owner sees the proposed ordering on a single card.
- Top gaps: R1-02 — “Compare both plans” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: The service distinguishes a shared path from a conflicting write.
- Top gaps: R1-03 — API adoption.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: Replies already check plan freshness.
- Top gaps: R1-04 — A joint scheduling decision needs authority over both projects.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify canonical write claims and a serialized admission test — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Before changing either project, require current authorization for each affected project and its operation. Otherwise keep the ordering advisory or collect separate approvals on the same decision. Test an owner who can read both projects but edit only one. Neither unauthorized state nor holds should change. — protect the recorded decision — Security.
3. Expand the existing card to show both projects and their overlapping rollout windows — let the owner inspect the actual result before acting — Design. Also report late discoveries over all confirmed conflicts. Show raw counts and unknown outcomes. — keep the pilot measure honest — Product.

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
