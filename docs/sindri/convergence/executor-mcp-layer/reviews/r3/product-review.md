---
lens: productReview
verdict: PASS
findings: 3 (CRITICAL 0, HIGH 0, MEDIUM 2, LOW 1)
top: P1, P2, P3
---

# Product Review: Executor MCP and session startup

_Reviewed by /productReview on 2026-12-21 | Mode: mvp_

## Verdict: SHIP

The approved deliverable is a design with repeatable tests. It covers the four clients, reversible installation, live discovery and explicit memory recovery. P1 and P2 identify inexpensive checks before rollout. P3 qualifies the setup promise. No production savings have been measured.

## Lens checklist (mvp)

| Lens item | Result |
|---|---|
| Scope check | Keep the four adapters, private launch credentials, route restoration, compact listing, full lookup, clone checks, refresh, memory preview and recovery. Keep shell and Cursor rules in PR 4 per the interview. Cut explicit memory compaction from the first feasibility trial only. |
| Persona clarity | One developer installs Sindri and opens checkouts across clients. The switch between checkouts in a running desktop app lacks recovery instructions (P2). |
| Timeline reality | The design has no time box. The packet gives no basis for promising four desktop integrations and two sweeps in two weeks. First test native accounting on the four existing clients (P1). |
| Riskiest assumption | The client's fixed input leaves room under 12,000 tokens. Measure the pinned fixture with optional catalogs removed before building the adapters (P1). |
| Build vs. skip | Reuse the profile, Git lookup, gateway, doctor and sync command. Build per-provider readiness, credential binding, change notices and reversible publication. Skip a new preferences screen and persistent schema index. |

## Strengths

1. A failed provider probe leaves other installations usable.
2. TP-14 tests discovery and calls after the visible tool list stays unchanged.
3. Default startup must pass with memory intact, so savings cannot depend on consent to rewrite it.

## Concerns

| # | Severity | Concern | Recommendation |
|---|---|---|---|
| P1 | MEDIUM | tdd.html#roi and TP-24 require native counts. The paired comparison cannot run until Executor exists. A missing counter or an oversized fixed prompt could block acceptance even with all optional schemas removed. | Run a preliminary count on each existing client with the pinned repo, prompt and intact memory and no optional schemas. Record the counter source and remaining budget. Keep the paired test for acceptance. |
| P2 | MEDIUM | PR 1 step 5 invalidates the bearer on checkout change. Product page “Open a checkout” covers registration only. Opening another registered checkout in one desktop process can leave the developer unsure how to resume calls. | Specify whether switching triggers a new launch or requires reopening the client. Test switching between two registered checkouts, refusing the old session and successfully calling from the new one. |
| P3 | LOW | Product page “Run setup” promises eight Sindri tools for every verified provider. TP-8 preserves explicit full mode even after a successful probe. | Qualify the eight-tool default with “unless you explicitly selected full.” |
 
## Scope Suggestions

### Cut
- Omit the compacted-memory variant from the initial input measurement. Retain it in the acceptance suite.

### Keep
- Preserve the per-provider rollout and the opt-out test with mixed registrations.

### Add
- Include a desktop checkout switch in the bug sweep.

## Key Questions for the Team

1. Where does each client expose its native first-request count?
2. How much of the budget remains before loading optional schemas?
3. What action restores access after changing the open folder?

## Recommended Next Action

Capture one initial reading per client on the pinned fixture before implementing PR 1. Flag missing counters immediately.

verdict: PASS
