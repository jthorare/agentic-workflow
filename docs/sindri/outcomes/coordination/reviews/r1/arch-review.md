---
lens: archReview
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: AC1
---
# Architecture review of coordination

## Edge Case Matrix

| Boundary | Dependency unavailable | Invalid or malicious input | Load 10x | State leakage |
|---|---|---|---|---|
| Claim comparison and admission | OK — PR 2 retains conflicts on incomplete context | OK — PR 2 uses repository and semantic identity | AC1 | AC1 |

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| AC1 | HIGH | archReview | doc.md REQ-2, prs/pr-01.md in-memory lookup and prs/pr-02.md comparison | A symmetric decision key deduplicates a known pair. It cannot serialize two concurrent admissions when neither project appears in the other snapshot. Pairwise checks also miss a three-project dependency cycle. | Compare and append against one expected resource generation inside a lease-checked transaction. Retry on a changed generation. Check the resulting dependency graph for cycles before releasing work. Test simultaneous first arrivals and A→B→C→A. |

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 3 | AC1 requires one explicit contract. |
| Scalability | 3 | AC1 |
| Maintainability | 3 | The existing ledger can retain claims. An in-memory index alone cannot arbitrate competing writers. |

The blanket default in status.md under Decisions covers proposed rules, thresholds and examples. No production calibration is claimed. The suggested test values here are synthetic.

Formal check — TLC not run. The output constraint permits only this review file, so no model or TLC report was written. A separate in-memory enumeration of two actors, each reading then writing once, gives six valid orderings. Four allow both reads before either write. This illustrates the missing atomicity and does not verify the implementation.

## Verdict

NEEDS WORK because AC1 leaves an acceptance requirement without a reliable implementation boundary.

verdict: NEEDS_WORK
