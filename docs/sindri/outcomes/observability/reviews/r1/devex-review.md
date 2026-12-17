---
lens: planDevexReview
verdict: NEEDS_WORK
findings: 3 (CRITICAL 0, HIGH 1, MEDIUM 2, LOW 0)
top: DX-OBS-1, DX-OBS-2, DX-OBS-3
---

# Plan Devex Review — Workflow observability

## Findings by severity

### CRITICAL
None.

### HIGH

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| DX-OBS-1 | HIGH | planDevexReview | prs/pr-01.md:16, prs/pr-02.md:22, product-design.html:142 | API adoption. PR 2 counts pull requests while the product example counts bugs. A contributor can change the denominator by splitting one bug across two PRs. Evidence: absent — searched the data contract, acceptance criteria and PR tests for an end-to-end example of unit key and frozen cutoff. | Give the metric definition an explicit unit and example mapping. Show one bug with two PRs and four attempts. Test that bug completion counts once and PR readiness counts twice. |

### MEDIUM

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| DX-OBS-2 | MEDIUM | planDevexReview | prs/pr-02.md:11, prs/pr-03.md:14 | Setup and docs. The pilot requires opt-in. Evidence: absent — searched setup, repository settings and rollout for the exact enable and disable steps. | Add a copyable fixture walkthrough to the feature reference with the setting, default, scope, first visible result and rollback check. |
| DX-OBS-3 | MEDIUM | planDevexReview | prs/pr-02.md:22, tdd.html:144 | Diagnostics. Evidence: absent — searched error codes, recovery and tests for a diagnostic example covering an incomplete page. | Give the failure a stable reason and show cutoff, incomplete source and how to replay that cutoff. Test the redacted message on the fixture. |

### LOW
None.

## Per-dimension summary

| Dimension | Worst severity | Findings |
|---|---|---|
| API ergonomics | HIGH | 1 |
| Setup and install | MEDIUM | 1 shared with docs |
| Errors and observability | MEDIUM | 1 |
| Documentation | MEDIUM | Same setup finding |
| Backward compatibility | None | 0. Existing behavior remains the default in prs/pr-02.md:11. |
| Ramp-up | HIGH | Same adoption finding |

Time to first success estimate: ~15 minutes assuming an installed toolkit, an onboarded scratch repo, local fixtures and the proposed walkthrough. Excludes compilation and service provisioning.

Tribal knowledge: unit key and frozen cutoff, repository opt-in location and failure recovery owner. The packet supplies doc.md, tdd.html, product-design.html, status.md and three PR cards in place of plan.md, engineering.md and TASKS.md.

## Verdict

DX-OBS-1 leaves the pilot dependent on unwritten configuration or interpretation.

verdict: NEEDS_WORK
