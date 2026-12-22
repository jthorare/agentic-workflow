---
lens: archReview
verdict: BLOCKED
findings: 9 (CRITICAL 1, HIGH 2, MEDIUM 4, LOW 2)
top: A1, A2, A3, A4, A5
---
# Architecture Review — Executor MCP and session startup

Reviewed 2026-12-21 with archReview.

## Verdict: REDESIGN

A1 loses an edit to MEMORY.md. A2 changes discovery for an unselected provider. A3 leaves the lazy index stale.

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 2 | A2 mixes provider and home scope |
| Scalability | 3 | A4 lacks bounds on subscriber writes |
| Maintainability | 1 | A1 relies on a non-atomic file precondition |

## Component Diagram
```mermaid
graph LR
  S[setup.sh] --> P[providers/lib.sh]
  P --> E[Executor]
  E --> M[McpEndpoint]
  M --> T[McpToolTable]
  M --> K[ToolkitSupervisor]
  S --> Y[scripts/sync-memories.sh]
  Y --> F[MEMORY.md]
```
These dependencies have no required cycle. No new tables. The profile owns preferences, setup owns the marker and the supervisor owns live toolkit state.

## Data Flow Diagram
```mermaid
graph LR
  ToolkitSupervisor -->|revision| McpEndpoint
  McpEndpoint -->|SSE snapshot| McpGatewayBridge
  McpGatewayBridge -->|list_changed| Codex
  Executor -->|full header| McpToolTable
  McpToolTable -->|schemas| Executor
```

## Sequence Diagram
```mermaid
sequenceDiagram
  participant S as setup.sh
  participant E as Executor
  participant M as McpEndpoint
  participant T as McpToolTable
  S->>E: Discover context_query
  E->>M: tools/list with full header
  M->>T: List
  T-->>M: Full schemas
  M-->>E: Catalog
  alt Found
    E-->>S: context_query
    S->>S: Publish executor-ready
  else Missing
    E-->>S: Probe failed
    S->>S: Keep routes and clear marker
  end
```

## Top Risks
| Risk | Impact | Likelihood | Mitigation |
|---|---|---|---|
| A1 concurrent save | high | medium | Preserve displaced file |
| A2 mixed installation | high | medium | Scope readiness |
| A3 stale schemas | high | medium | Invalidate Executor index |

## Edge Case Matrix
| Boundary | Dependency unavailable | Invalid input | Load 10x | State leakage |
|---|---|---|---|---|
| setup.sh to provider registration | OK — TP-5 | OK — TP-4 rejects redirects | OK — pr-01:13 fixed four providers | A2 |
| Executor to McpToolTable | OK — pr-02 marker fallback and doctor | OK — TP-10 repo rejection | A5 | A3 |
| ToolkitSupervisor to McpGatewayBridge | OK — TP-15,17 | OK — TP-15 stale revision | A4 | OK — TP-16 cancellation |
| sync-memories.sh to MEMORY.md | OK — TP-21 failed backup | A1 | A6 | OK — TP-22 mirror isolation |

- A1 CRITICAL, prs/pr-04.md:35–37,45. Final comparison and rename are separate. Preserve the actual displaced inode with atomic exchange and retain it privately on conflict, or move the original to a private unique path before validation and publish only with no-replace. Restore on mismatch only if the path remains vacant. Report conflicts and retain all versions. Test both in-place and rename saves after the final comparison. A lock that only setup honors cannot exclude an editor.
- A2 HIGH, prs/pr-02.md:17–20. setup.sh:5 permits Claude-only setup. Its empty home-wide marker makes an existing Codex gateway list eight tools without Executor. Codex opt-out also clears Claude readiness. Scope readiness to the configured gateway via a provider argument and per-provider record. Default unknown clients to full, preserve explicit overrides and test mixed opt-out.
- A3 HIGH, prs/pr-03.md:28–32 and tdd.html#refresh. The stdio gateway notifies its client. Nothing instructs Executor itself to reread the full index on a changed pair. Define its own full-catalog subscription or mandatory fresh lookup. Test search, describe and call for a newly started toolkit and removal after stop while compact names stay identical.
- A4 MEDIUM, prs/pr-03.md:28–31. Bound each subscriber to the newest snapshot, cancel stalled writes and test one slow reader alongside a healthy reader under a burst.
- A5 MEDIUM, prs/pr-01.md discovery. Specify how concurrent lookups share a full-index fetch without crossing authorization contexts. Count upstream requests under ten simultaneous searches.
- A6 MEDIUM, prs/pr-04.md:35. Two complete copies can exhaust disk. Exercise a short second write and clean only owned partial files before retry.
- A7 MEDIUM, source check. Move these untagged defaults to open questions or mark each agent default. In pr-01:19–26 tag digest verification, 127.0.0.1:4312/mcp, listener ownership, redirect refusal, token source and variable, three HTTP registrations, stdio forwarding, dry-run and doctor classifications. In pr-02 tag profile hash preservation, failed-read fallback and marker clearing on reconfiguration. In pr-03 tag subscriber ordering, duplicate suppression, polling fallback and call replay prohibition. In pr-04 tag shell wrappers, separate mutations, Cursor elevation and rollback preservation. Decision references D1–D6 in status.md cover product thresholds and scope. Existing line numbers, measured counts and protocol examples are references.
- A8 LOW, doc.md Ph5. Attribute the written budget exception rule to an owner decision or agent default.
- A9 LOW, doc.md Ph6. Attribute issue filing, written closure and a second clean walk to an owner decision or agent default.

## Formal check — violation

Embedded report for prs/pr-04.md:35–37. TLC 2.19 checked one compactor, one external edit and one file after both copies. TypeOK bounds the phase, file and edit flag. Preserve requires the edit to survive. No liveness or crash claim.

| State | Actor | Result |
|---|---|---|
| 1 | Compactor line 35 | Both copies contain old bytes |
| 2 | Compactor line 36 | Check passes |
| 3 | Editor line 45 | New bytes replace old bytes |
| 4 | Compactor line 37 | Pointer replaces new bytes. Neither copy has them |

Preserve failed at depth 4. With an abstract atomic conditional publish, the same properties passed for six distinct states at depth 4. NoPublish and NoRace both failed as expected in both models. The fixed model assumes the atomic guard. It does not verify a filesystem implementation.

```tla
---- MODULE Memory ----
CONSTANT Guard
VARIABLES phase, edited, file
vars == <<phase,edited,file>>
Init == phase="copy" /\ edited=FALSE /\ file="old"
\* pr-04:35 both copies have old bytes
Check == phase="copy" /\ file="old" /\ phase'="checked" /\ UNCHANGED <<edited,file>>
\* pr-04:45 external concurrent edit
Edit == ~edited /\ edited'=TRUE /\ file'="new" /\ UNCHANGED phase
\* pr-04:36 pointer rename
Publish == phase="checked" /\ (~Guard \/ file="old") /\ file'="pointer" /\ phase'="done" /\ UNCHANGED edited
Next == Check \/ Edit \/ Publish \/ UNCHANGED vars
Spec == Init /\ [][Next]_vars
TypeOK == phase \in {"copy","checked","done"} /\ edited \in BOOLEAN /\ file \in {"old","new","pointer"}
Preserve == edited => file="new"
NoPublish == file # "pointer"
NoRace == ~(phase="checked" /\ edited)
====
```
Run SPECIFICATION Spec with CONSTANT Guard = FALSE then TRUE and INVARIANT TypeOK Preserve. Substitute each witness for Preserve separately.

## Missing Error Handling
A1 needs a recoverable conflict path. A3 needs an index refresh failure path that reports stale discovery.

## Suggested Improvements (Prioritized)
| Severity | Improvement | Effort | Impact |
|---|---|---|---|
| CRITICAL | A1 preserve concurrent writes | M | Prevent lost prose |
| HIGH | A2 isolate setup and A3 refresh lazy discovery | M | Keep tools discoverable |
| MEDIUM | A4–A7 bound work and attribute defaults | S | Predictable failures |
| LOW | A8–A9 cite sweep rules | S | Traceable acceptance |

verdict: BLOCKED
