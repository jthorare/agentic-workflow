---
lens: planDevexReview
verdict: NEEDS_WORK
findings: 4 (CRITICAL 0, HIGH 2, MEDIUM 2, LOW 0)
top: DX-1, DX-2, DX-3, DX-4
---

# Plan Devex Review — Executor MCP and session startup

**Plan:** docs/sindri/convergence/executor-mcp-layer  
**Reviewed:** 2026-12-21

## Summary
Time to first success is an estimated 5 minutes for one signed-in provider with a running Sindri, a working credential source and cached binaries. Allow two minutes for setup, two for restart and one for doctor and an upstream call. A clean home lacks a documented path to that credential. A partial provider install can change discovery for another client. The packet supplies engineering and task coverage through tdd.html and four PR cards in place of standalone plan.md, engineering.md and TASKS.md.

## Findings by severity
### CRITICAL
None.

### HIGH
- **DX-1 Setup / install.** Setup can validate credentials in its shell while a freshly launched desktop client cannot resolve them.
  - Evidence: absent — searched prs/pr-01.md:20–25,35–38, tdd.html setup and product-design.html for provisioning, runtime environment inheritance and fresh launches. The card names AW_EXECUTOR_TOKEN and a private source without connecting them.
  - Fix: Specify who provisions the private credential, how each client obtains it after setup exits and how to repair a missing reference. Test a fresh process outside the install shell with one real discovery and upstream call per provider. Preserve direct routes if that client cannot authenticate.
- **DX-2 Backwards compatibility.** Running setup for Claude alone can shrink an existing Codex list to eight tools even when Codex has no Executor.
  - Evidence: setup.sh:5 supports --providers. prs/pr-02.md:18–21 publishes one home-wide marker after selected probes and reads it for every ordinary list. prs/pr-01.md:13 promises to leave other providers intact.
  - Fix: Gate automatic compact mode on a verified client registration. Preserve full discovery for unidentified or unconfigured clients and retain explicit preferences. Add mixed-provider install, opt-out and failed-reconfiguration tests.

### MEDIUM
- **DX-3 API surface ergonomics.** Temporary recovery writes a persistent preference. A successful setup retry will still list the full catalog.
  - Evidence: prs/pr-02.md:13,19,29 recommends setting full until recovery and gives explicit settings precedence.
  - Fix: Document how to remove only the temporary preference, preserve an earlier explicit setting and verify the effective list after retry. Test absent → temporary full → absent.
- **DX-4 Docs completeness.** New users cannot find the planned migration instructions in the installation guide.
  - Evidence: absent — searched prs/pr-01.md:15–28 and the other cards for README, planning/PROVIDERS.md and setup help. The named documentation edit targets .agents/rules/mcp-servers.md.
  - Fix: Include setup help and a provider guide with first launch, doctor output, --no-executor, profile precedence and a preview that leaves memory intact.

### LOW
None.

## Per-dimension summary
| Dimension | Worst severity | Findings |
|---|---|---|
| API surface ergonomics | MEDIUM | 1 |
| Setup / install (time-to-first-success ~5 min) | HIGH | 1 |
| Error messages & observability | None | 0 |
| Docs completeness | MEDIUM | 1 |
| Backwards compatibility | HIGH | 1 |
| Ramp-up cost (tribal-knowledge items 2) | None independent | 0 |

**Tribal knowledge**
1. Credential handoff from the installer to a desktop launch (DX-1).
2. Restoring omitted profile preference after emergency full mode (DX-3).

## Verdict
DX-1 and DX-2 leave fresh launches and mixed-provider upgrades without a reliable route to less common tools.
verdict: NEEDS_WORK
