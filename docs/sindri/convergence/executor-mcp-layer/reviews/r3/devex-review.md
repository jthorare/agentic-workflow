---
lens: planDevexReview
verdict: PASS
findings: 2 (CRITICAL 0, HIGH 0, MEDIUM 2, LOW 0)
top: DX-1, DX-2
---
# Plan Devex Review — Executor MCP and session startup

**Plan:** docs/sindri/convergence/executor-mcp-layer  
**Reviewed:** 2026-12-21

## Summary
The packet supplies engineering details and tasks through the TDD and four PR cards. Setup preserves existing routes on failure and describes an explicit opt-out. Time to first success is an estimated 5 minutes for one installed provider with a warm build cache, working OS credential store and registered checkout. Allow three minutes for setup and two for relaunch, doctor and one discovery call. Memory recovery and partial setup need clearer CLI contracts.

## Findings by severity
### CRITICAL
None.

### HIGH
None.

### MEDIUM
- **DX-1 API surface ergonomics.** The owner can preview compaction but has no specified invocation for the protected restore. A manual copy could overwrite a later edit.
  - Evidence: absent — searched for restore commands, --restore, --undo and backup selection in the TDD, product page and prs/pr-04.md lines 8–13, 21–22, 35–40 and 46–47. The card specifies the restore algorithm and tests only.
  - Fix: Define a restore command accepting the exact backup path. Print it after compaction. Test that command against an edited pointer and two timestamped backups.
- **DX-2 Error messages & observability.** An installer running unattended cannot tell which registrations kept their previous routes from a specified exit status.
  - Evidence: absent — searched for exit status, exit code and partial success in prs/pr-01.md lines 37–42, prs/pr-02.md lines 20–22 and the TDD. Doctor distinguishes failures, but setup can succeed for Claude and fail for Codex.
  - Fix: Specify the exit status for partial setup and print one result per provider with its active route and retry command. Assert both outputs in TP-9.

### LOW
None.

## Per-dimension summary
| Dimension | Worst severity | Findings |
|---|---|---|
| API surface ergonomics | MEDIUM | 1 |
| Setup / install (time-to-first-success ~5 min) | None | 0 |
| Error messages & observability | MEDIUM | 1 |
| Docs completeness | None | 0 |
| Backwards compatibility | None | 0 |
| Ramp-up cost (tribal-knowledge items 2) | None | 0 |

### Tribal knowledge
1. Protected memory restore invocation and backup selection (DX-1).
2. Installer exit status when one provider retains its direct routes (DX-2).

## Verdict
DX-1 and DX-2 need CLI details before their acceptance tests can be scripted, with no high or critical issues.
verdict: PASS
