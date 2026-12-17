# Consolidated Plan Review — Knowledge

**Plan:** . · **Round:** 1 (full review) · **Reviewed:** 2026-12-16
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings
| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | HIGH | archReview | doc.md REQ-2 and REQ-3, prs/pr-01.md KnowledgeRevision, prs/pr-02.md promotion | AK1 — The proposed revision stores evidence hashes but omits a reproducible evaluation manifest. A candidate can appear better after a model change or by scoring another copy of the same incident in the holdout. | Bind each disposition to an incident-group split digest, provider and model versions, harness, tools, budget, paired results and before/after maintained instruction counts. Reject overlapping incidents, missing providers and no reduction. Test a cross-harness duplicate and changed model. |
| R1-02 | HIGH | planDesignReview | mockups/card.html:6–7, prs/pr-03.md:12 | D-KNO-1 — “Compare removal evidence” only toggles “Example follow-up”. | The expansion describes a future approval. Show the two candidate lines, executable replacement and pending provider counterexample side by side. Keep the retain action reachable. |
| R1-03 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:23, product-design.html:142 | DX-KNO-1 — API adoption. Promotion requires a replay on every supported provider. A contributor cannot tell how to satisfy a pending provider evaluation. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of provider replay matrix. | List the supported adapters and their replay entry points. Show a paired failing fixture and valid counterexample with versioned results. Mark unsupported runs pending. |
| R1-04 | HIGH | cso | prs/pr-01.md:27 and prs/pr-02.md:21 | SEC-K01 — Source text and approved guidance need separate execution boundaries. A confirmed correction can contain quoted tool instructions. Hashing and approving the correction does not make the quoted content safe to replay as a privileged instruction across harnesses. | Publish only the separately reviewed rule body. Store source excerpts as untrusted evidence outside the instruction channel. Never let retrieved text expand tool permissions. Test a benign rule with a quoted write instruction across all four providers and assert zero attempted writes. |
| R1-05 | MEDIUM | productReview | tdd.html#roi | P-KNW-01 — Ten duplicates in 100 rules become 7.5% after adding 34 unique rules. The ratio meets the reduction target without eliminating a duplicate. | Freeze the audited baseline. Report removed duplicates and new duplicates separately alongside net instruction count. |
| R1-06 | MEDIUM | productReview | product-design.html and prs/pr-03.md | P-KNW-02 — Missing provider evidence holds deletion but offers no cadence for revisiting it. | List the missing provider and last attempt. Reopen the same proposal when the missing evaluation arrives against unchanged inputs. |
| R1-07 | MEDIUM | planDesignReview | product-design.html:142, prs/pr-03.md:14 | D-KNO-2 — Offline behavior leaves a first visit without a timestamp or result undefined. | Specify loading, no records, unavailable and retry for the panel. Distinguish an empty inbox from an unavailable inbox. |
| R1-08 | MEDIUM | planDesignReview | doc.md:87–88 | D-KNO-3 — Narrow keyboard proof omits native reading order, status announcements and contrast. | Check accessible names, announced status changes, keyboard decision and focus return. Test 4.5:1 body text and 3:1 focus contrast. |
| R1-09 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | DX-KNO-2 — Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| R1-10 | MEDIUM | planDevexReview | prs/pr-02.md:23, tdd.html:144 | DX-KNO-3 — Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering an unavailable adapter. | Give the failure a stable reason and show provider version, missing fixture and how to retry only that provider. Test the redacted message on the fixture. |

## Ledger updates
None.

## Top tensions (cross-lens)
1. Evidence density — Architecture and Design (R1-01 and R1-02). Showing every stored field makes the card difficult to scan. Show one reason first and expand to the removed rule and provider-by-provider results.
2. No tension between Architecture and Devex: persist the exact inputs and outcome and exercise the same contract in a copyable fixture (R1-01 and R1-03).
3. No tension between Architecture and Security: persist the exact inputs and outcome and enforce the trust boundary before accepting the result (R1-01 and R1-04).
4. No tension between Design and Devex: show the recorded evidence on demand and exercise the same contract in a copyable fixture (R1-02 and R1-03).
5. No tension between Design and Security: show the recorded evidence on demand and enforce the trust boundary before accepting the result (R1-02 and R1-04).
6. Safe setup — Devex and Security (R1-03 and R1-04). A turnkey example can teach users to trust unchecked input. Ship a synthetic fixture and a rejected counterexample with no live permissions.

## Per-lens highlights

### Product
- Top wins: Retiring duplicates reduces maintenance.
- Top gaps: R1-05 — Ten duplicates in 100 rules become 7.5% after adding 34 unique rules.
- File: `./reviews/r1/product-review.md`

### Architecture
- Top wins: A source revision can supersede obsolete guidance.
- Top gaps: R1-01 — The proposed revision stores evidence hashes but omits a reproducible evaluation manifest.
- File: `./reviews/r1/arch-review.md`

### Design
- Top wins: The proposal stays visible when evidence is incomplete.
- Top gaps: R1-02 — “Compare removal evidence” only toggles “Example follow-up”.
- File: `./reviews/r1/design-review.md`

### Devex
- Top wins: Paired tests include a valid control.
- Top gaps: R1-03 — API adoption.
- File: `./reviews/r1/devex-review.md`

### Security
- Top wins: Raw sources stay local.
- Top gaps: R1-04 — Source text and approved guidance need separate execution boundaries.
- File: `./reviews/r1/security-review.md`

## Recommended next actions
1. Specify a frozen evaluation manifest with one replay per provider — give the runtime and the contributor one reproducible acceptance check — Architecture and Devex.
2. Publish only the separately reviewed rule body. Store source excerpts as untrusted evidence outside the instruction channel. Never let retrieved text expand tool permissions. Test a benign rule with a quoted write instruction across all four providers and assert zero attempted writes. — protect the recorded decision — Security.
3. Expand the existing card to show the removed rule and provider-by-provider results — let the owner inspect the actual result before acting — Design. Freeze the audited baseline. Report removed duplicates and new duplicates separately alongside net instruction count. — keep the pilot measure honest — Product.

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
