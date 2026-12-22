# Consolidated Plan Review — Executor MCP and session startup

**Plan:** /Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer · **Round:** 1 (full review) · **Reviewed:** 2026-12-21
**Lenses applied:** productReview, archReview, planDesignReview, planDevexReview, cso · **Carried:** none

## Normalized findings

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-01 | CRITICAL | archReview | prs/pr-04.md:35–37,45 | A1 TLC found that an editor can save MEMORY.md after the last comparison and lose those bytes when the pointer replaces it. | Move the original to a unique private path before validation. Publish and restore only into a vacant path. Retain conflicting versions and test both in-place and rename saves. |
| R1-02 | HIGH | productReview, archReview, planDevexReview | prs/pr-02.md:17–21 | P1, A2, DX-2 A Claude-only upgrade can switch an existing Codex client without Executor to eight tools. | Scope automatic readiness to the verified provider registration. Keep unknown clients on full discovery and honor explicit preferences. Test mixed upgrades, failures and opt-out. |
| R1-03 | HIGH | archReview | prs/pr-03.md:28–32 | A3 Gateway notices leave Executor's own index stale. | Refresh its full catalog on revision changes or query afresh. Test search, describe and call across toolkit start and stop with identical compact names. Report refresh failure. |
| R1-04 | HIGH | cso | prs/pr-01.md:20–26 | SEC-1 A replacement loopback listener can receive the bearer on reconnect. | Verify server identity before sending credentials on every connection, including doctor and shim. Use verified TLS or a private authenticated transport. Test listener replacement and recovery. |
| R1-05 | HIGH | cso | prs/pr-01.md:20–25,35–36 | SEC-2 Shared Executor lacks trusted session and checkout identity for call, execute and resume. | Bind requests through the launcher or a session bridge. Reject absent, overridden or mismatched scope before upstream work. Test two simultaneous checkouts and cross-session resume. |
| R1-06 | HIGH | planDevexReview | prs/pr-01.md:20–25,35–38 | DX-1 A fresh desktop launch may lack AW_EXECUTOR_TOKEN after setup exits. | Specify private credential provisioning and runtime retrieval per client. Probe a fresh launch without inherited shell credentials and retain direct routes on failure. |
| R1-07 | MEDIUM | archReview | prs/pr-03.md:28–31 | A4 Slow readers can stall delivery. | Keep only the latest snapshot per subscriber, cancel stalled writes and test a healthy reader during a burst. |
| R1-08 | MEDIUM | archReview | prs/pr-01.md discovery | A5 Concurrent index fetches lack sharing rules. | Coalesce within a single authorization scope and count requests for ten concurrent searches. |
| R1-09 | MEDIUM | archReview | prs/pr-04.md:35 | A6 The second backup write can exhaust disk. | Test short writes and clean only owned partial files. |
| R1-10 | MEDIUM | archReview | prs/pr-01.md through pr-04.md | A7 Transport, fallback, event ordering and shell rules lack attribution. | Tag each item enumerated in A7 as an agent default or move it to open questions. |
| R1-11 | MEDIUM | productReview | tdd.html#roi, TP-24 | P2 Fixed startup input may already reach 12,000 tokens. | Measure native first input per provider with optional catalogs disabled before implementation. Keep paired trials. |
| R1-12 | MEDIUM | planDesignReview | prs/pr-04.md:45 | UX1 The user gets no recovery instructions on a conflicting save. | Report preserved paths and the preview command. Assert the message in interruption tests. |
| R1-13 | MEDIUM | planDesignReview, planDevexReview | prs/pr-01.md:27, prs/pr-02.md:29 | UX2, DX-3 Doctor omits temporary full discovery and setting full persists after recovery. | Print the fallback command and show how to restore the exact previous preference, including absence. Test the effective list after retry. |
| R1-14 | MEDIUM | planDevexReview | prs/pr-01.md:15–28 | DX-4 Installation help lacks migration instructions. | Cover first launch, doctor, opt-out, preference precedence and memory preview in setup help and the provider guide. |
| R1-15 | MEDIUM | cso | prs/pr-04.md steps 2,6 | SEC-3 A topic alias can expose private prose during sync. | Skip symlinks and private device/inode matches before reading descriptions or copying. Test both aliases and an ordinary topic. |
| R1-16 | LOW | archReview | doc.md Ph5 | A8 Budget exception rule lacks a source. | Attribute the rule in the generating source. |
| R1-17 | LOW | archReview | doc.md Ph6 | A9 Issue filing, written closure and repeat walk lack sources. | Attribute all three in the generating source. |
| R1-18 | LOW | productReview | prs/pr-04.md | P3 Different shell instructions can distort startup savings. | Pin identical rule versions in both fixtures. |

## Top tensions (cross-lens)

1. No tension between Product and Architecture: both require isolated provider readiness (R1-02).
2. No tension between Product and Devex: both require partial upgrade coverage (R1-02).
3. Product and Security (R1-02, R1-04) — Keep discovery available without sending credentials to an unverified listener. Keep direct Sindri routes until authentication succeeds.
4. No tension between Architecture and Devex: verified registrations preserve mixed installs (R1-02, R1-06).
5. Architecture and Security (R1-03, R1-05) — Share refresh signals while keeping delegated authority private. Refresh schemas separately from authorization and check every call.
6. Devex and Security (R1-06, R1-04) — Unattended startup needs credentials. Verify the endpoint before releasing credentials from a private source and test a clean desktop launch.

## Per-lens highlights
### Product
- Top wins — Paired trials and mandatory token counts.
- Top gaps — Partial upgrades and unknown fixed input.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r1/product-review.md`
### Architecture
- Top wins — Existing catalog and supervisor need no new tables.
- Top gaps — Lost edits and stale discovery.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r1/arch-review.md`
### Design
- Top wins — Warnings include preview commands.
- Top gaps — Conflict and outage recovery text.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r1/design-review.md`
### Devex
- Top wins — Doctor distinguishes listener failures.
- Top gaps — Desktop credentials and mixed upgrades.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r1/devex-review.md`
### Security
- Top wins — Setup checks listener ownership and excludes secrets from config.
- Top gaps — Runtime identity on both sides of the relay.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r1/security-review.md`

## Recommended next actions
1. Preserve concurrent saves and test both editor write patterns to prevent data loss (Architecture, R1-01).
2. Authenticate reconnects and bind delegated actions to each session. Verify clean desktop launches to protect credentials and checkout scope (Security and Devex, R1-04 through R1-06).
3. Scope readiness per provider and refresh Executor's index so partial upgrades and toolkit changes preserve discovery (Product, Architecture and Devex, R1-02 and R1-03).

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | NEEDS_WORK |
| Architecture | arch-review.md | BLOCKED |
| Design | design-review.md | PASS |
| Devex | devex-review.md | NEEDS_WORK |
| Security | security-review.md | NEEDS_WORK |

## Overall verdict
R1-01 blocks release because compaction can destroy a concurrent save.
verdict: BLOCKED
