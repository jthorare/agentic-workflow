---
lens: cso
verdict: PASS
findings: 1 (CRITICAL 0, HIGH 0, MEDIUM 1, LOW 0)
top: SEC-O01
---

# Security review · observability

## Coverage
| Category | Status |
|---|---|
| A01 Broken Access Control | findings: 1 |
| A02 Cryptographic Failures | No findings. |
| A03 Injection | No findings. |
| A04 Insecure Design | No findings. |
| A05 Security Misconfiguration | No findings. |
| A06 Vulnerable & Outdated Components | No findings. |
| A07 Identification & Authentication Failures | No findings. |
| A08 Software & Data Integrity Failures | No findings. |
| A09 Security Logging & Monitoring Failures | No findings. |
| A10 SSRF | No findings. |

## OWASP Top 10 findings

### A01 — Broken Access Control
- **SEC-O01 · Cached totals can reveal excluded activity after access changes** [MEDIUM]
  - Where: prs/pr-01.md:25–27 and prs/pr-03.md:12
  - Attack: A viewer can lose access to a run after a snapshot freezes. Hiding the detail while still returning its time, tokens or contribution to the total leaks activity through a small cohort.
  - Mitigation: Partition cached results by effective permissions and recheck visibility before aggregating or exporting. On permission drift recompute the authorized cohort or withhold the entire snapshot. Test a revoked viewer against detail, totals and export together.

### A02 — Cryptographic Failures
No findings.

### A03 — Injection
No findings.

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
No findings.

### R — Repudiation
No findings.

### I — Information Disclosure
See SEC-O01.

### D — Denial of Service
No findings.

### E — Elevation of Privilege
No findings.

## Verdict
- **Critical findings:** 0
- **High findings:** 0
- **Recommendation:** SHIP

Track SEC-O01 as privacy hardening.

verdict: PASS
