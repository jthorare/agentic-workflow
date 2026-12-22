---
lens: cso
verdict: NEEDS_WORK
findings: 3 (CRITICAL 0, HIGH 2, MEDIUM 1, LOW 0)
top: SEC-1, SEC-2, SEC-3
---

# Threat Model — Executor MCP and session startup

**Mode:** plan  
**Source:** /Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer  
**Reviewed:** 2026-12-21

## Summary
Setup checks the listener and keeps secrets out of configuration. The packet leaves two runtime checks unspecified. Clients need to authenticate the listener after setup, and Executor needs a trusted caller scope for each delegated action. The memory mirror also needs a test for aliases of private files.

## Coverage
| Category | Status |
|---|---|
| A01 Broken Access Control | 2 findings, SEC-2 and SEC-3 |
| A02 Cryptographic Failures | No findings. |
| A03 Injection | No findings. |
| A04 Insecure Design | SEC-2, counted under A01 |
| A05 Security Misconfiguration | No findings. |
| A06 Vulnerable & Outdated Components | N/A — no release or dependency versions specified for review |
| A07 Identification & Authentication Failures | 1 finding, SEC-1 |
| A08 Software & Data Integrity Failures | No findings. |
| A09 Security Logging & Monitoring Failures | No findings. |
| A10 SSRF | No findings. |

## OWASP Top 10 findings
### A01 — Broken Access Control
- **SEC-2 Shared Executor lacks a caller binding for delegated calls** [HIGH]
  - Where: prs/pr-01.md:20–25,35–36 and prs/pr-02.md full_index. GatewayVerbs.cs derives the repository from the caller's directory. A shared HTTP listener has its own directory. The plan names one bearer and gives no equivalent binding for call, execute or resume.
  - Attack: A request from an unregistered checkout could inherit a registered session's scope if the relay reuses cached upstream context. A mismatch test against Sindri alone cannot prove the relay sent the right identity.
  - Mitigation: Bind delegated operations to trusted session and checkout context from the launcher or a per-session bridge. Keep indexing separate. Reject missing or mismatched scope, caller-supplied overrides and cross-session resumes. Test two simultaneous clients, one unregistered, through Executor. Require refusal before upstream work and success for the authorized client.
- **SEC-3 A topic alias can bypass the mirror exclusion** [MEDIUM]
  - Where: prs/pr-04.md Graph context steps 2 and 6. scripts/sync-memories.sh:84–114 selects regular files with a test that follows symbolic links and copies their contents.
  - Attack: If a second topic links to the private original or backup, a later explicit sync can copy private prose under an eligible basename.
  - Mitigation: Skip symbolic links and aliases sharing the private files' device and inode before copying or reading descriptions. Extend isolation with both aliases and an unrelated ordinary topic.

### A02 — Cryptographic Failures
No findings.

### A03 — Injection
No findings.

### A04 — Insecure Design
SEC-2 covers delegation through a shared process.

### A05 — Security Misconfiguration
No findings.

### A06 — Vulnerable & Outdated Components
N/A — no version selected in the packet. PR 1 requires a pinned digest.

### A07 — Identification & Authentication Failures
- **SEC-1 Setup verification expires when the listener stops** [HIGH]
  - Where: prs/pr-01.md:20–26 and TP-4. Setup rejects a foreign listener, but the three HTTP configurations retain a plain loopback URL and a bearer reference.
  - Attack: If a different local process owns the port after a restart, a reconnecting provider could send the bearer to it before discovering the mismatch.
  - Mitigation: Require authenticated server identity before sending credentials on every connection, including doctor and the shim. Use a trusted local TLS endpoint with verified identity or a private authenticated transport. Fail closed for unsupported clients. Extend TP-4 with a listener replacement after successful setup. Require zero sentinel bytes at the replacement and successful recovery with the real listener.

### A08 — Software & Data Integrity Failures
No findings.

### A09 — Security Logging & Monitoring Failures
No findings.

### A10 — SSRF
No findings.

## STRIDE findings
### S — Spoofing
SEC-1 covers listener identity. SEC-2 covers caller identity.
### T — Tampering
No findings.
### R — Repudiation
No findings.
### I — Information Disclosure
SEC-1 covers the bearer. SEC-3 covers private prose.
### D — Denial of Service
No findings.
### E — Elevation of Privilege
SEC-2 covers delegated authority.

## Verdict
- **Critical findings:** 0
- **High findings:** 2
- **Recommendation:** FIX-CRITICAL-FIRST

verdict: NEEDS_WORK
