---
lens: productReview
verdict: NEEDS_WORK
findings: 3 (CRITICAL 0, HIGH 1, MEDIUM 1, LOW 1)
top: P1, P2, P3
---
# Product Review: Executor MCP and session startup

_Reviewed by /productReview on 2026-12-21 | Mode: mvp_

## Verdict: ITERATE

P1 blocks shipping. A developer can upgrade Claude Code alone and lose discovery in an existing Codex session when it next lists tools.

## Lens checklist (mvp)

| Lens item | Result |
|---|---|
| Scope check | Keep four transports across providers, reversible registration, compact discovery, live refresh, clone checks and optional memory recovery. Separate shell guidance from the startup experiment. |
| Persona clarity | One developer uses several clients against the same Sindri home. P1 tests that developer upgrading one client. |
| Timeline reality | Four cards plus real-client measurements and two sweeps have no duration estimates. I would reserve the first two weeks for registration and compact discovery, then run the remaining acceptance checks before rollout. |
| Riskiest assumption | The fixed startup input leaves room for eight Sindri tools and Executor. Measure the minimum input first (P2). |
| Build vs. skip | Reuse the catalog, Git checks, gateway and managed block writer. Build the missing transport probes, refresh stream and local recovery. Skip a separate shell policy experiment in the discovery comparison. |

## Strengths
1. The control uses the same prompt and capabilities as the proposed setup.
2. A missing token reading stops acceptance.
3. Explicit compaction preserves both a readable topic and a backup.

## Concerns
| # | Severity | Concern | Recommendation |
|---|---|---|---|
| P1 | HIGH | prs/pr-02.md, setup.sh and McpToolTable rows. The probe covers selected providers. The shared executor-ready file switches every default client to eight tools. An existing unselected Codex installation without Executor loses discovery after Claude-only setup. | Apply automatic compact mode only to connections configured by successful setup. Keep other clients on full discovery and preserve explicit profile precedence. Test two clients sharing a home before and after a single-provider upgrade and opt-out. |
| P2 | MEDIUM | tdd.html#roi and TP-24. The pinned repo has a 55,580-byte AGENTS.md. How much each provider actually includes is unknown. The first startup check comes in the memory card, after registration work. | Before building, measure native first-input counts with optional MCP catalogs disabled in disposable homes. If fixed input already reaches 12,000, flag the failing provider immediately. Retain the paired acceptance trials. |
| P3 | LOW | prs/pr-04.md includes new shell instructions alongside startup measurements. Different rules in control and treatment could obscure the savings from discovery. | Install identical rules on both sides and record the rule version. Cut any extra shell behavior comparison from the MVP. |

## Scope Suggestions
### Cut
- Exclude shell policy changes from the difference between trial configurations.
### Keep
- Preserve the approved limits and the opt-out for each provider.
### Add
- Include a partial upgrade fixture alongside the clean-home fixtures.

## Key Questions for the Team
1. Which signal tells Sindri that this client passed its Executor probe?
2. How many tokens does each provider consume before optional tools load?
3. Which instructions do the paired fixtures share?

## Recommended Next Action
Exercise a Claude-only upgrade alongside an existing direct Codex connection. Verify both can still find context_query.

verdict: NEEDS_WORK
