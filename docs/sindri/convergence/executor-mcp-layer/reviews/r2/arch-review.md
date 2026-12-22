---
lens: archReview
verdict: PASS
findings: 4 (CRITICAL 0, HIGH 0, MEDIUM 2, LOW 2)
top: R1-07, R1-09, R1-16, R1-17
prior: 9 checked (fixed 5, open 4)
---
# Architecture delta review — Executor MCP and session startup

## Prior findings
| id | severity | status | evidence |
|---|---|---|---|
| R1-01 | CRITICAL | fixed | prs/pr-04.md:39 retains the displaced inode and publishes and restores without replacement. TP-21 exercises both save types. |
| R1-02 | HIGH | fixed | prs/pr-02.md:20–23 scopes readiness to a validated gateway registration. TP-9 covers mixed providers. |
| R1-03 | HIGH | fixed | prs/pr-03.md:39 fetches current schemas per lookup and call and rejects stale dispatch. TP-14 tests removal. |
| R1-07 | MEDIUM | open | prs/pr-03.md still lacks a slow subscriber bound. |
| R1-08 | MEDIUM | fixed | prs/pr-03.md:39 explicitly chooses independent full fetches under caller authorization. |
| R1-09 | MEDIUM | open | prs/pr-04.md:37 still lacks short-write cleanup tests. |
| R1-10 | MEDIUM | fixed | prs/pr-01,02,04 line 17 and pr-03 line 26 attribute implementation and test defaults. |
| R1-16 | LOW | open | doc.md Ph5 budget exception attribution unchanged. |
| R1-17 | LOW | open | doc.md Ph6 filing and repeat walk attribution unchanged. |

TLC checked one compactor, one file and one external save by rename or open handle. Move, comparison and no-replace publication were separate steps. TypeOK and Preserve passed across 17 states at depth 5. Preserve requires edited bytes at the live or retained path. Both witness checks reached their targets, a competing save after verification and an open-handle write surviving publication. The model excludes crashes and filesystem failures.

```mermaid
sequenceDiagram
participant S as sync-memories.sh
participant M as MEMORY.md
participant D as Private sibling directory
S->>D: Move MEMORY.md without replacement
S->>D: Compare retained inode with copies
S->>M: Link pointer or restore without replacement
alt Competing save exists
M-->>S: Keep both paths and report conflict
else Vacant
M-->>S: Link succeeds, retained inode remains
end
```

## New findings
None.

## Verdict
R1-01 through R1-03 are fixed. The remaining rows are nonblocking. No new tables.

verdict: PASS
