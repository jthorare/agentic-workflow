---
lens: archReview
verdict: NEEDS_WORK
findings: 4 (CRITICAL 0, HIGH 2, MEDIUM 2, LOW 0)
top: F1, F2, F3, F4
---
# Architecture Review — Executor MCP and session startup

Reviewed 2026-12-21 at 1712d661a4.

## Verdict: NEEDS WORK

F1 leaves the first production transport unverified. F2 can leave Claude without its index even though backup bytes survive.

## Scores

| Dimension | Score | Notes |
|---|---|---|
| Complexity | 2 | Four launch paths depend on broker and trust behavior in F1. |
| Scalability | 3 | F3 limits notification latency under contention. |
| Maintainability | 2 | F2 needs an explicit recovery protocol. |

## Component diagram

```mermaid
graph LR
 setup.sh --> providers/lib.sh
 setup.sh --> install-executor.sh
 Launcher --> OS[OS credential store]
 Launcher --> Executor
 Executor --> McpEndpoint
 GatewayVerbs --> McpGatewayBridge
 McpGatewayBridge --> McpEndpoint
 McpEndpoint --> McpToolTable
 McpEndpoint --> ToolkitSupervisor
 setup.sh --> sync-memories.sh
```

## Data flow

```mermaid
graph LR
 setup.sh -->|verified UUID| R[executor-ready.d]
 R --> McpToolTable
 Profile -->|explicit preference| McpToolTable
 ToolkitSupervisor -->|generation and revision via McpEndpoint| McpGatewayBridge
 McpGatewayBridge -->|list_changed| Codex
 Executor -->|full list| McpToolTable
 McpToolTable -->|schemas| Executor
```

## Sequence

```mermaid
sequenceDiagram
 participant C as Codex
 participant E as Executor
 participant S as McpEndpoint
 participant G as GitRepoLocator
 C->>E: call with session bearer
 E->>S: tools/list full
 alt unavailable
 S-->>E: discovery failed
 E-->>C: unavailable without dispatch
 else fresh
 S-->>E: schemas
 E->>S: call with bound checkout
 S->>G: resolve registered root
 G-->>S: root or refusal
 S-->>E: result or refusal
 E-->>C: result or refusal
 end
```

No circular build dependency proposed. Setup probes the external listener before route migration. The profile and per-registration files determine visibility. Git identity still determines checkout access. No new table or foreign key is needed. McpToolTable.cs:34–76 already implements the eight names and full override.

## Top risks

| Risk | Impact | Likelihood | Mitigation |
|---|---|---|---|
| F1 Unsupported client launch | High | Medium | Native transport proof |
| F2 Missing index | High | Medium | Restart recovery |
| F3 Delayed notice | Medium | Medium | Slow reader test |

## Edge case matrix

OK cites a specified check or existing implementation. Planned tests have not run.

| Boundary | Dependency unavailable | Invalid input | Load 10x | State leakage |
|---|---|---|---|---|
| Setup → provider launcher | F1 | OK — TP-2 preserves changed entries | OK — TP-1 fixed provider count | F1 |
| Executor → McpEndpoint | OK — TP-14 refuses stale lookup | OK — TP-4 scope rejection | F4 | OK — TP-4 foreign resume |
| Gateway → McpToolTable | OK — pr-02:21 full on unreadable profile | OK — pr-02:22 UUID validation | OK — McpToolTable.cs:36 lazy compact list | OK — TP-9 isolated markers |
| ToolkitSupervisor → gateway stdout | OK — TP-13 reconnect | OK — TP-15 stale revision | F3 | OK — TP-16 EOF |
| sync-memories.sh → MEMORY.md | F2 | OK — TP-21 collision | F2 | OK — TP-22 private copies |

## Findings and missing error handling

- F1 HIGH — prs/pr-01.md:20–27,36–40. Setup pins a download but identifies no distribution, release or implementation supplying the trust anchor, session exchange and bound upstream calls. The four provider writers register URLs or commands. No implementation target owns native desktop launch, client trust configuration, or renewal when the short-lived credential expires. A successful initial probe can leave an active client unable to call. Identify the binary and broker interface, map each launch path to its trust and renewal mechanism, and test a real call beyond expiry from each clean launch. Keep direct routes on unsupported clients.
- F2 HIGH — prs/pr-04.md:38 and TP-21. Kill the process after moving MEMORY.md and before linking its replacement. No error handler runs. The next size check can skip the missing index. Record a recoverable pending move before displacement and reconcile it before scanning on restart. Restore only into a vacant path and report competing saves. Test forced termination during both compaction and rollback, including a large source that lengthens comparison.
- F3 MEDIUM — prs/pr-03.md:30–34. McpGatewayBridge.cs:257–268 holds the write semaphore across a potentially blocked WriteAsync. A 150 ms connection timeout cannot bound that wait. Define the 500 ms measurement with draining stdout, bound pending revisions and exercise stalled-reader recovery and cancellation.
- F4 MEDIUM — prs/pr-03.md Graph context. Each lookup rebuilds a full list. Ten concurrent lookups multiply enumeration and serialization. Measure full-list latency and peak memory under concurrent calls, set a concurrency limit and return an explicit busy error without stale dispatch.

## Source audit

status.md D1–D5 cover REQ-1 through REQ-8 including timing, byte and token limits. PR cards designate remaining implementation and test details as agent defaults. TDD reproduction defaults cover sample count and fixture sizes. No additional untagged independent limit or rule found.

## Formal check

TLC PASS for preservation of one competing rename during one compaction with atomic move, comparison and no-replace link (11 distinct states, depth 5). The witness excluding a save in the vacant interval failed as expected. No crashes, open handles, rollback or durability modeled. This does not resolve F2. Run logs under ~/.agentic-workflow/runs/20261222/064847-93801-0 and 064850-94941-0.

## Suggested improvements

| Severity | Improvement | Effort | Impact |
|---|---|---|---|
| HIGH | F1 pin and test client integrations | L | Keeps calls working |
| HIGH | F2 recover pending moves | M | Restores index after interruption |
| MEDIUM | F3 exercise backpressure | M | Bounds queued notices |
| MEDIUM | F4 cap discovery concurrency | M | Bounds memory |

verdict: NEEDS_WORK
