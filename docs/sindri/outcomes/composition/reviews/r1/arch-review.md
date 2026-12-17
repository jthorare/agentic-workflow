---
lens: archReview
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: AP1
---
# Architecture review of composition

## Edge Case Matrix

| Boundary | Dependency unavailable | Invalid or malicious input | Load 10x | State leakage |
|---|---|---|---|---|
| Plan compiler and child launch | OK — PR 2 joins the existing child on retry | OK — PR 2 rejects incompatible payloads | AP1 | OK — PR 2 forbids inherited authority |

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| AP1 | HIGH | archReview | doc.md REQ-2 and REQ-3, prs/pr-01.md typed plan and prs/pr-02.md child call | The compiler pins child contracts but leaves the worst-case cost calculation and reservation owner undefined. Two parallel children can independently fit the same remaining parent allowance. | Define checked bounds for branch maximum, parallel sum, loop cardinality, retries and nested calls. Reserve once before dispatch using the parent run, node, item and revision. Reject overflow or missing bounds. Test two 6-unit children under a 10-unit limit and crash replay. |

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 3 | AP1 requires one explicit contract. |
| Scalability | 3 | AP1 |
| Maintainability | 3 | Graph revisions and packet source maps suffice. Budget ownership needs a durable reservation or a demonstrated equivalent in the existing runtime. |

The blanket default in status.md under Decisions covers proposed rules, thresholds and examples. No production calibration is claimed. The suggested test values here are synthetic.

Formal check — TLC not run. The output constraint permits only this review file, so no model or TLC report was written. A separate in-memory enumeration of two actors, each reading then writing once, gives six valid orderings. Four allow both reads before either write. This illustrates the missing atomicity and does not verify the implementation.

## Verdict

NEEDS WORK because AP1 leaves an acceptance requirement without a reliable implementation boundary.

verdict: NEEDS_WORK
