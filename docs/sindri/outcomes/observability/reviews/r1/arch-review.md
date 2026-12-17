---
lens: archReview
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: AO1
---
# Architecture review of observability

## Edge Case Matrix

| Boundary | Dependency unavailable | Invalid or malicious input | Load 10x | State leakage |
|---|---|---|---|---|
| Eligibility and usage joins | OK — PR 2 suppresses results after incomplete reads | OK — PR 1 pins metric definitions and cutoff | OK — PR 2 pages through the frozen cutoff | AO1 |

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| AO1 | HIGH | archReview | doc.md REQ-1 and REQ-2, prs/pr-01.md cohort identity and prs/pr-02.md PR counts | The owner example counts bugs while the pilot counts PRs. The plan gives no stable mapping from one intake to sibling PRs or abandoned work with no PR. A PR-only denominator can silently drop exactly the failures the product intends to show. | Freeze an intake ID before PR creation. Separate PR-level rates from intake outcomes. Persist a many-to-many membership snapshot, attribute a shared session once, and show unallocated costs. Test one abandoned intake and another with two PRs. |

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 3 | AO1 requires one explicit contract. |
| Scalability | 5 | PR 2 pages through the frozen cutoff |
| Maintainability | 3 | Use ledger enrollment and versioned membership references. Current workflow rows alone cannot reconstruct historical membership. |

The blanket default in status.md under Decisions covers proposed rules, thresholds and examples. No production calibration is claimed. The suggested test values here are synthetic.

Formal check — TLC not run. The output constraint permits only this review file, so no model or TLC report was written.

## Verdict

NEEDS WORK because AO1 leaves an acceptance requirement without a reliable implementation boundary.

verdict: NEEDS_WORK
