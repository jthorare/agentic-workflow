---
lens: planDesignReview
verdict: PASS
findings: 3 (CRITICAL 0, HIGH 0, MEDIUM 2, LOW 1)
top: UX1, UX2, UX3
---

# Plan Design Review — Executor MCP and session startup

**Plan** `docs/sindri/convergence/executor-mcp-layer`  
**Reviewed** 2026-12-21

## Inputs available

| Input | Present? |
|---|---|
| plan.md | No. Packet equivalent doc.md, tdd.html and four PR briefs available |
| design-brief.md | No. Packet equivalent product-design.html available |
| product.md | No. Packet equivalent product-design.html and status.md available |
| .impeccable.md | No |
| design-tokens.json | No |

## Summary

The packet groups tasks around setup, checkout selection, live tools and memory. The CLI offers a preview before any rewrite. A successful rewrite needs clearer directions for restoring the retained copy. Setup should identify which providers actually switched to compact discovery.

## Ratings

| Dimension | Rating | Top gap |
|---|---|---|
| Information architecture | 5/5 | UX3, mode exception |
| Interaction states | 4/5 | UX2, mixed setup outcome |
| User flow completeness | 4/5 | UX1, finding the restore action |
| Accessibility | 5/5 | No custom controls |
| Brand/voice consistency | N/A — missing .impeccable.md | No brand reference |

## Surface × state coverage

References use PR number and line in prs/pr-*.md. GAP marks unspecified output. The gateway emits machine events only. Cursor owns the existing permission dialog (PR4:29). Neither introduces an interactive screen (status.md:30).

| Surface | Loading | Error | Empty | Success |
|---|---|---|---|---|
| Setup and opt-out | GAP | PR1:39 | PR2:22 | PR2:34–36, mixed outcome display GAP |
| Doctor | GAP | PR1:29 | PR1:29 disabled | PR1:41 |
| Open checkout and register clone | GAP | PR2:39 | PR2:24 unregistered | PR2:38–39 |
| Memory warning and preview | GAP | PR4:39 | PR4:36 | PR4:35 |
| Compact and restore | GAP | PR4:39,47 | PR4:36,47 | PR4:46, restore directions GAP |

### Accessibility sub-table

| Surface | Keyboard | Screen reader | Contrast | Focus mgmt |
|---|---|---|---|---|
| Setup and opt-out | CLI PR1:21 | Provider named PR1:39 | Terminal | Shell |
| Doctor | CLI PR1:41 | Text and JSON PR1:41 | Terminal | Shell |
| Checkout | CLI PR2:24 | Text command product-design.html:145 | Terminal | Shell |
| Memory preview | CLI PR4:35 | Unified diff PR4:35 | Terminal | Shell |
| Compact and restore | Flag PR4:13 | Conflict paths PR4:39 | Terminal | Shell |

## Detailed findings

### Information architecture (5/5)

- Product-design.html:145 groups tasks under “Run setup” and “Open a checkout.”
- “Each verified provider lists eight Sindri tools” (product-design.html:145) omits “An explicit profile setting wins” (PR2:13).

Recommended changes

- UX3 LOW. Mention explicit full mode beside the eight-tool promise.

### Interaction states (4/5)

- PR1:39 says “report the affected provider” on conflict.
- PR2:36 tests “Upgrade Claude alone with a legacy Codex gateway” without specifying the final user-visible list of active modes.

Recommended changes

- UX2 MEDIUM. Name each provider while checking it. End setup with each provider's effective mode, route retained or replaced, and retry action where needed. Use the existing mixed-provider fixture to check this text. Short local commands need no new progress widgets.

### User flow completeness (4/5)

- “The timestamped backup lets you undo compaction” (product-design.html:145) gives no user action to trigger the protected restore described in PR4:13.
- “Report all paths, byte counts and the preview command on conflict” (PR4:39) leaves successful users without equivalent directions.

Recommended changes

- UX1 MEDIUM. Show the backup path and exact protected restore invocation after success. Include that action in the memory section. Run the printed command in PR4:46 and verify refusal when the pointer has later edits.

### Accessibility (5/5)

- “The CLI reads the same checks for text and JSON” (PR1:41) provides textual status.
- “Print a unified diff locally” (PR4:35) supplies textual change markers.

Recommended changes

- Keep status words and diff markers readable with color disabled. Window focus and contrast remain under terminal control.

## Verdict

Interaction states and flow completeness each score 4 with localized changes to CLI guidance. No dimension scores below 4.
verdict: PASS
