# Consolidated Plan Review — Executor MCP and session startup

**Plan:** /Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer · **Round:** 3 (full review) · **Reviewed:** 2026-12-21
**Lenses applied:** Product, Architecture, Design, Devex, Security · **Carried:** none

## Normalized findings

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R3-01 | HIGH | archReview | prs/pr-01.md:20–27,36–40 | F1 The plan names no Executor distribution implementing the broker contract. A clean desktop launch can pass setup and lose calls when the bearer expires. | Pin a release, assign client trust and renewal to concrete launchers, and make a real call after expiry on all four clients. Keep direct routes where unsupported. |
| R3-02 | HIGH | archReview | prs/pr-04.md:38–39, TP-21 | F2 A process killed after moving MEMORY.md but before publishing the pointer leaves the index missing. The next scan can skip it. | Record pending moves before displacement. Reconcile before scanning, restore only to vacant paths and report competing saves. Test forced termination during compaction and rollback. |
| R1-07 | MEDIUM | archReview | prs/pr-03.md:30–34 | F3 Slow stdout readers can block the write semaphore past the 500 ms deadline. | Specify draining stdout for timing, bound queued revisions and test stalls, recovery and cancellation. |
| R1-09 | MEDIUM | archReview | prs/pr-04.md:37 | Prior A6 The second private copy can exhaust free space. | Test disk exhaustion during each copy and cleanup without changing the original. |
| R1-11 | MEDIUM | productReview | tdd.html#roi, TP-24 | P1 Native counts may be missing or fixed startup input alone may consume the 12,000-token budget. | Check each client's counter and fixed cost on the pinned fixture before building adapters. |
| R1-13 | MEDIUM | planDesignReview, planDevexReview | prs/pr-01.md:29, prs/pr-02.md:31 | Prior UX2 and DX-3 Doctor omits temporary full mode and the override persists after repair. | Explain how to return to the prior setting after discovery recovers. |
| R1-14 | MEDIUM | planDevexReview | prs/pr-01.md:17–30 | Prior DX-4 Installation help lacks migration instructions. | Document route replacement, preservation and opt-out in setup help. |
| R1-15 | MEDIUM | cso | prs/pr-04.md:24,36–40, TP-22 | SEC-2 A topic alias can expose a private original through sync and index generation. | Exclude symlinks and aliases of private files before reads. Test mirrored bytes and descriptions. |
| R3-03 | MEDIUM | archReview | prs/pr-03.md:39 | F4 Independent full catalog fetches have no concurrency bound. | Measure latency and peak memory under concurrent calls, cap concurrency and signal busy without stale dispatch. |
| R3-04 | MEDIUM | productReview | prs/pr-01.md:40, product-design.html#clone | P2 Switching registered checkouts invalidates the session without explaining how to resume. | Document relaunch or automatic rebinding and verify the old session fails while the new one works. |
| R3-05 | MEDIUM | planDesignReview, planDevexReview | prs/pr-04.md:13,35–39,46–47 | UX1 and DX-1 No user command selects a backup and performs the protected restore. | Define and print the exact restore command. Test two backups and a subsequently edited pointer. |
| R3-06 | MEDIUM | planDesignReview, planDevexReview | prs/pr-01.md:37–42, TP-9 | UX2 and DX-2 Partial setup lacks a specified exit status and summary of active routes. | Report each provider's mode, retained route and retry command. Assert the exit status and text in TP-9. |
| R3-07 | MEDIUM | cso | prs/pr-01.md:23,41,50 | SEC-1 Child processes could inherit AW_EXECUTOR_TOKEN undetected. | Strip it from descendants, test shell, hook and tool environments without logging secrets, and retain direct routes if isolation fails. |
| R1-16 | LOW | archReview | doc.md Ph5 | Prior A8 The written exception rule lacks local attribution. | Cite the decision or mark the exception as an agent default. |
| R1-17 | LOW | archReview | doc.md Ph6 | Prior A9 The tracker and written closure requirements lack local attribution. | Attribute the issue filing, written closure and repeat walk rules. |
| R1-18 | LOW | productReview | prs/pr-04.md, TP-24 | Prior P3 Different shell instructions can distort measured savings. | Hold shell instructions constant across the paired comparison and record their versions. |
| R3-08 | LOW | productReview, planDesignReview | product-design.html:145, TP-8 | P3 and UX3 The eight-tool promise omits explicit full mode. | State the explicit preference exception beside the default. |

## Ledger updates

None.

## Top tensions (cross-lens)

1. Client availability and credential isolation (Architecture R3-01, Security R3-07). Renewing a credential keeps calls working, but passing it to child processes expands access. Require both a successful post-expiry call and an empty child credential check before retiring direct routes.
2. Automatic recovery and user-selected restore (Architecture R3-02, Design and Devex R3-05). Repair a missing index automatically only when the destination remains vacant. Offer explicit backup selection when edits compete.

## Per-lens highlights

### Product
- Top wins: Paired startup trials include intact memory and preserve opt-out.
- Top gaps: Check native counters early and explain checkout switching.
- File: `reviews/r3/product-review.md`

### Architecture
- Top wins: Per-provider markers preserve fallback. TLC checked a competing rename across 11 states.
- Top gaps: Launcher renewal lacks an implementation target. The model excludes crashes and rollback.
- File: `reviews/r3/arch-review.md`

### Design
- Top wins: Preview shows a local diff before changes.
- Top gaps: State the active provider modes and show how to restore.
- File: `reviews/r3/design-review.md`

### Devex
- Top wins: Doctor shares checks between text and JSON.
- Top gaps: Specify partial setup exit status and backup selection.
- File: `reviews/r3/devex-review.md`

### Security
- Top wins: The plan binds calls to checkout and session and verifies the listener on reconnect.
- Top gaps: Test descendant environments and aliases of private memory.
- File: `reviews/r3/security-review.md`

## Recommended next actions

1. Pin Executor and test all four launchers after token expiry, including child isolation, before retiring direct routes (Architecture and Security).
2. Record and reconcile pending memory moves. Force termination during compaction and rollback to prove the index returns without overwriting edits (Architecture).
3. Specify the restore command and partial setup results so users and automation can recover safely (Design and Devex).

## Lens status

| Lens | File | Status |
|---|---|---|
| Product | product-review.md | PASS |
| Architecture | arch-review.md | NEEDS_WORK |
| Design | design-review.md | PASS |
| Devex | devex-review.md | PASS |
| Security | security-review.md | PASS |

## Overall verdict

R3-01 and R3-02 leave credential renewal and interrupted memory moves unresolved.
verdict: NEEDS_WORK
