---
lens: cso
verdict: PASS
findings: 2 (CRITICAL 0, HIGH 0, MEDIUM 2, LOW 0)
top: SEC-1, SEC-2
---
# Threat Model — Executor MCP and session startup

**Mode:** plan  
**Source:** /Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer  
**Reviewed:** 2026-12-21

## Summary
The launcher verifies the listener before sending credentials. Executor checks checkout and session scope at dispatch, including resume. Two isolation tests would strengthen the plan before rollout. This review assesses the proposed controls, without a running implementation.

## Coverage
| Category | Status |
|---|---|
| A01 Broken Access Control | findings: 1 |
| A02 Cryptographic Failures | No findings. |
| A03 Injection | No findings. |
| A04 Insecure Design | No findings. |
| A05 Security Misconfiguration | findings: 1 |
| A06 Vulnerable & Outdated Components | N/A — no dependency versions proposed for review |
| A07 Identification & Authentication Failures | No findings. |
| A08 Software & Data Integrity Failures | No findings. |
| A09 Security Logging & Monitoring Failures | No findings. |
| A10 SSRF | No findings. |

## OWASP Top 10 findings
### A01 — Broken Access Control
- **SEC-2 Private memory can enter sync through a topic alias** [MEDIUM]
  - Where: prs/pr-04.md lines 24 and 36–40, scripts/sync-memories.sh lines 90–114, TP-22.
  - Attack: The prefix excludes generated filenames. A sibling notes.md symlink pointing to the generated original still passes the existing regular-file test. The copy and description reader follow the link, exposing prose to other providers. This requires an alias in the local memory directory.
  - Mitigation: Skip symlinks and aliases of private file identities before copying or reading descriptions. Test both mirror bytes and the provider index with an alias and an unrelated ordinary topic.
### A02 — Cryptographic Failures
No findings.
### A03 — Injection
No findings.
### A04 — Insecure Design
No findings.
### A05 — Security Misconfiguration
- **SEC-1 Verify client-only token injection in descendants** [MEDIUM]
  - Where: prs/pr-01.md lines 23, 41 and 50, TP-4 and TP-6.
  - Attack: The plan restricts AW_EXECUTOR_TOKEN to the client. The sentinel test checks arguments and diagnostic output but misses inherited environments. If a provider passes the variable to a shell, hook or unrelated stdio tool, that child receives a live bearer for the original session. Checkout binding limits its scope.
  - Mitigation: Run a child fixture for each supported launch path and verify the variable is absent without logging its value. Strip it from child environments and retain direct routes if isolation fails.
### A06 — Vulnerable & Outdated Components
N/A — no dependency versions proposed for review.
### A07 — Identification & Authentication Failures
No findings.
### A08 — Software & Data Integrity Failures
No findings.
### A09 — Security Logging & Monitoring Failures
No findings.
### A10 — SSRF
No findings.

## STRIDE findings
### S — Spoofing
SEC-1 covers inherited session credentials.
### T — Tampering
No findings.
### R — Repudiation
No findings.
### I — Information Disclosure
SEC-1 and SEC-2 cover child environments and private topic aliases.
### D — Denial of Service
No findings.
### E — Elevation of Privilege
SEC-1 covers a child gaining the parent’s session privileges.

## Verdict
- **Critical findings:** 0
- **High findings:** 0
- **Recommendation:** SHIP

verdict: PASS
