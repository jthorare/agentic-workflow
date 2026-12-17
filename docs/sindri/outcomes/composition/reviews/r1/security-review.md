---
lens: cso
verdict: NEEDS_WORK
findings: 1 (CRITICAL 0, HIGH 1, MEDIUM 0, LOW 0)
top: SEC-W01
---

# Security review · composition

## Coverage
| Category | Status |
|---|---|
| A01 Broken Access Control | No findings. |
| A02 Cryptographic Failures | No findings. |
| A03 Injection | findings: 1 |
| A04 Insecure Design | No findings. |
| A05 Security Misconfiguration | No findings. |
| A06 Vulnerable & Outdated Components | No findings. |
| A07 Identification & Authentication Failures | No findings. |
| A08 Software & Data Integrity Failures | No findings. |
| A09 Security Logging & Monitoring Failures | No findings. |
| A10 SSRF | No findings. |

## OWASP Top 10 findings

### A01 — Broken Access Control
No findings.

### A02 — Cryptographic Failures
No findings.

### A03 — Injection
- **SEC-W01 · A typed string can still carry an untrusted expression** [HIGH]
  - Where: prs/pr-02.md:17–19 and prs/pr-01.md:27
  - Attack: A child result or external ticket can supply a valid string containing workflow reference syntax. Rendering it as a second template could resolve a different upstream field inside an approved operation. Schema checks alone do not distinguish data from references.
  - Mitigation: Parse references exclusively from reviewed graph definitions. Bind incoming values once as literal data, preserve the untrusted marker through child returns and fence prompt inputs. Test a string containing a reference to a private output. No additional field may resolve.

### A04 — Insecure Design
No findings.

### A05 — Security Misconfiguration
No findings.

### A06 — Vulnerable & Outdated Components
No findings.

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
No findings.

### T — Tampering
See SEC-W01.

### R — Repudiation
No findings.

### I — Information Disclosure
No findings.

### D — Denial of Service
No findings.

### E — Elevation of Privilege
No findings.

## Verdict
- **Critical findings:** 0
- **High findings:** 1
- **Recommendation:** FIX-CRITICAL-FIRST

Resolve SEC-W01 before implementation.

verdict: NEEDS_WORK
