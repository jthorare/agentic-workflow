# Consolidated Plan Review — Executor MCP and session startup

**Plan:** /Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer · **Round:** 2 (diff vs r1) · **Reviewed:** 2026-12-21
**Lenses applied:** Product, Architecture, Design, Devex, Security · **Carried:** none

## Normalized findings

| id | severity | lens | location | finding | recommended fix |
|---|---|---|---|---|---|
| R1-07 | MEDIUM | arch | prs/pr-03.md:28–31 | A4 Slow readers can stall delivery. | Keep only the latest snapshot per subscriber, cancel stalled writes and test a healthy reader during a burst. |
| R1-09 | MEDIUM | arch | prs/pr-04.md:37 | A6 The second backup write can exhaust disk. | Test short writes and clean only owned partial files. |
| R1-11 | MEDIUM | product | tdd.html#roi, TP-24 | P2 Fixed startup input may already reach 12,000 tokens. | Measure native first input per provider with optional catalogs disabled before implementation. Keep paired trials. |
| R1-13 | MEDIUM | design, devex | prs/pr-01.md:29, prs/pr-02.md:31 | UX2, DX-3 Doctor omits temporary full discovery and setting full persists after recovery. | Print the fallback command and show how to restore the exact previous preference, including absence. Test the effective list after retry. |
| R1-14 | MEDIUM | devex | prs/pr-01.md:17–30 | DX-4 Installation help lacks migration instructions. | Cover first launch, doctor, opt-out, preference precedence and memory preview in setup help and the provider guide. |
| R1-15 | MEDIUM | security | prs/pr-04.md:36–40 | SEC-3 A topic alias can expose private prose during sync. | Skip symlinks and private device/inode matches before reading descriptions or copying. Test both aliases and an ordinary topic. |
| R1-16 | LOW | arch | doc.md Ph5 | A8 Budget exception rule lacks a source. | Attribute the rule in the generating source. |
| R1-17 | LOW | arch | doc.md Ph6 | A9 Issue filing, written closure and repeat walk lack sources. | Attribute all three in the generating source. |
| R1-18 | LOW | product | prs/pr-04.md | P3 Different shell instructions can distort startup savings. | Pin identical rule versions in both fixtures. |

## Ledger updates

| id | status | note |
|---|---|---|
| R1-01 | fixed | prs/pr-04.md:39 retains the displaced inode and publishes and restores without replacement. TP-21 exercises both save types. |
| R1-02 | fixed | prs/pr-02.md:20–23 scopes readiness to a validated gateway registration. TP-9 covers mixed providers. |
| R1-03 | fixed | prs/pr-03.md:39 fetches current schemas per lookup and call and rejects stale dispatch. TP-14 tests removal. |
| R1-04 | fixed | prs/pr-01.md:22,37,48 requires verification of the installation trust anchor and IP before releasing credentials on every connection. The replacement listener must receive zero sentinel bytes. |
| R1-05 | fixed | prs/pr-01.md:23,40,48 binds the bearer to the session and checkout, denies missing scope and foreign resumes before dispatch and tests concurrent checkouts. |
| R1-06 | fixed | prs/pr-01.md:23,37,48 specifies OS credential retrieval by a launcher, a clean desktop launch and preservation of direct routes if the handoff fails. |
| R1-08 | fixed | prs/pr-03.md:39 explicitly chooses independent full fetches under caller authorization. |
| R1-10 | fixed | prs/pr-01,02,04 line 17 and pr-03 line 26 attribute implementation and test defaults. |
| R1-12 | fixed | prs/pr-04.md:39 now reports all paths, sizes and the preview command on conflict. Line 47 tests recovery paths. |

## Top tensions (cross-lens)

1. Recovery and measurement (Design, Devex and Product, R1-13 and R1-11). Full discovery restores access but a persistent override changes startup cost. Show how to restore the previous preference and record the effective mode before each trial.

## Per-lens highlights

### Product
- Top wins — Verified registrations isolate provider upgrades.
- Top gaps — Measure fixed input and pin shell rules.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r2/product-review.md`

### Architecture
- Top wins — TLC preserved saves in 17 modeled states. Schema lookups now use current data.
- Top gaps — Test stalled readers and short writes. Attribute sweep rules.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r2/arch-review.md`

### Design
- Top wins — Conflict messages identify paths and preview commands.
- Top gaps — Explain how to undo full discovery.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r2/design-review.md`

### Devex
- Top wins — The launcher retrieves credentials on clean desktop starts.
- Top gaps — Add migration and recovery guidance.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r2/devex-review.md`

### Security
- Top wins — Connections verify the listener and bind calls to the session and checkout.
- Top gaps — Exclude private file aliases before sync.
- File — `/Users/joi/personal/agentic-workflow/.claude/worktrees/wf-stage-todo-design-12-20-design_new/docs/sindri/convergence/executor-mcp-layer/reviews/r2/security-review.md`

## Recommended next actions

1. Measure each provider with optional catalogs disabled and identical shell rules to check the startup target (Product, R1-11 and R1-18).
2. Test aliases and short writes to protect private content and retained copies (Security and Architecture, R1-15 and R1-09).
3. Document first launch and preference restoration so users can reverse fallback after recovery (Design and Devex, R1-13 and R1-14).

## Lens status
| Lens | File | Status |
|---|---|---|
| Product | product-review.md | PASS |
| Architecture | arch-review.md | PASS |
| Design | design-review.md | PASS |
| Devex | devex-review.md | PASS |
| Security | security-review.md | PASS |

## Overall verdict
The revised plan closes R1-01 through R1-06, leaving six MEDIUM and three LOW findings.
verdict: PASS
