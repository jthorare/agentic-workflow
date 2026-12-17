---
lens: archReview
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: AK1
---
# Architecture review of knowledge

## Edge Case Matrix

| Boundary | Dependency unavailable | Invalid or malicious input | Load 10x | State leakage |
|---|---|---|---|---|
| Candidate evaluation and retirement | OK — PR 2 keeps missing evaluations pending | AK1 | OK — PR 2 bounds source windows | OK — PR 1 checks scope and tombstones |

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| AK1 | HIGH | archReview | doc.md REQ-2 and REQ-3, prs/pr-01.md KnowledgeRevision, prs/pr-02.md promotion | The proposed revision stores evidence hashes but omits a reproducible evaluation manifest. A candidate can appear better after a model change or by scoring another copy of the same incident in the holdout. | Bind each disposition to an incident-group split digest, provider and model versions, harness, tools, budget, paired results and before/after maintained instruction counts. Reject overlapping incidents, missing providers and no reduction. Test a cross-harness duplicate and changed model. |

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 3 | AK1 requires one explicit contract. |
| Scalability | 5 | PR 2 bounds source windows |
| Maintainability | 3 | Keep evaluation references local in the existing proposal store. Ledger tombstones survive fact expiry. |

The blanket default in status.md under Decisions covers proposed rules, thresholds and examples. No production calibration is claimed. The suggested test values here are synthetic.

Formal check — TLC not run. The output constraint permits only this review file, so no model or TLC report was written.

## Verdict

NEEDS WORK because AK1 leaves an acceptance requirement without a reliable implementation boundary.

verdict: NEEDS_WORK
