---
lens: archReview
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: AD1
---
# Architecture review of production

## Edge Case Matrix

| Boundary | Dependency unavailable | Invalid or malicious input | Load 10x | State leakage |
|---|---|---|---|---|
| Probe window and recovery | OK — PR 2 separates missing samples from zero failures | OK — PR 2 restricts destinations and methods | OK — PR 2 bounds observations by window | AD1 |

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| AD1 | HIGH | archReview | tdd.html Acceptance criteria, prs/pr-02.md window deduplication | The proposed key omits the requirement and deployment attempt. Two requirements that share a probe collide. One sparse sample can also hide a revised window that contains a confirmed breach. | Include requirement, deployment attempt and policy digest in the logical window key. Track provider revision and watermark separately. Replace earlier aggregates without summing them. Test two requirements on one probe and a late loss before the sample floor. |

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 3 | AD1 requires one explicit contract. |
| Scalability | 5 | PR 2 bounds observations by window |
| Maintainability | 3 | Use immutable observation events and existing cursors. Corrections require an explicit predecessor and winner. |

The blanket default in status.md under Decisions covers proposed rules, thresholds and examples. No production calibration is claimed. The suggested test values here are synthetic.

Formal check — TLC not run. The output constraint permits only this review file, so no model or TLC report was written.

## Verdict

NEEDS WORK because AD1 leaves an acceptance requirement without a reliable implementation boundary.

verdict: NEEDS_WORK
