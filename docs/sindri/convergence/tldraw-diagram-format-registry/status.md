# Status — tldraw-diagram-format-registry

**Title:** Tldraw Diagram Format Registry: 15 Visual Primitives Beyond Flowcharts
**Packet:** `/Users/joi/.agentic-workflow/jthorare-agentic-workflow/system-design/tldraw-diagram-format-registry`
**State:** Draft packet authored; script-checked (`draw_diagrams.mjs --check`, `build_share.py --check`, `verify_page.mjs --checks-only`). Ready for parent tldraw SVG render, `build_prs.py`, `apply_doc_style.py`, `build_share.py`, `write_packet.py`, and Playwright visual verification.

## Surfaces
Verified directly against `/Users/joi/personal/agentic-workflow` (read-only):
- **Guidance bottleneck:**
  - `config/voice/reply.md:39-40` (57 lines total) — names only flow, architecture, state, before/after; funnels to `draw_diagrams.mjs`.
  - `config/packs/style/plain/voice.md:18-22` — same 4-type diagram list.
  - `skills/system-design/SKILL.md:11,50-59,72-73,135-151,168` — `.mmd` only (`flowchart TB|LR`, `stateDiagram-v2`).
  - `skills/officeHours/SKILL.md:15`, `skills/syncDocs/SKILL.md:16`, `skills/bugFixOrchestrator/SKILL.md:118`, `skills/archReview/SKILL.md:3,10,21,57-72,134-142,189`, `skills/_shared/pr-body.md:6`.
- **Renderer & packet bottleneck:**
  - `skills/system-design/scripts/draw_diagrams.mjs:7,91-99,120-174` — discovers only `*.mmd`, runs `helpers.mermaid()`, remaps dark palette to Sindri tokens (`SINDRI` lines 60-66).
  - `skills/system-design/scripts/write_packet.py:34-40,43-48` — indexes only `*.mmd` in `diagrams/`. Downstream consumer `skills/system-design-video/scripts/packet-to-storyboard.ts:5` reads `packet.json["diagrams"][key]["mmd"]`.
- **Embedded HTML schema weakness:**
  - `skills/system-design/scripts/build_share.py:48,253-274,366-368,515-519` — `model` sections render static inline HTML `<div>` table boxes in 2 columns with a single generic SVG arrow (`ARROW`), zero table-to-table FK connectors, zero cardinality, zero constraint pills, and zero domain frames.
- **Schema & test infrastructure:**
  - `scripts/package.json:8` pins `"ajv": "8.20.0"` (already used via `Ajv2020` in `scripts/check-launcher.mjs:34-67`).
  - Existing bash test suites: `scripts/tests/system-design-diagrams.test.sh`, `scripts/tests/system-design-packet.test.sh`, `scripts/tests/system-design-share.test.sh`.

## Counts
- 15 non-flowchart diagram formats in canonical registry (+ format #0 Mermaid flowchart for branching logic only).
- 9 guidance/skill files to update (plus alignment with `skills/attach-diagram-to-pr` from `aw-skills-lean-core`).
- 57 baseline lines in `config/voice/reply.md` (cap after PR 4: <= 60 lines).
- 4 Mermaid diagrams in this packet (`overview.mmd`, `format-dispatch.mmd`, `render-pipeline.mmd`, `pr-dag.mmd`), each <= 10 nodes (cap 12).
- 4 PRs (`pr-01.md`..`pr-04.md`) + 2 mandatory closing sweeps (Performance sweep, Bug sweep).

## Decisions
- **D1 (Joi):** Define 15 concrete non-flowchart visual formats (calendar, queue, bar chart, line chart, pie chart + 10 high-leverage engineering/product formats) with an explicit "No Default Flowchart" rule.
- **D2 (Joi):** Make DBChart / dbdiagram.io-grade ER schema diagrams a first-class upgrade in `/system-design` and `build_share.py`, replacing cramped embedded static HTML schema cards with routed tldraw ER SVGs (colored headers, zebra rows, aligned name/type/constraint badges, row-anchored orthogonal crow's-foot connectors, domain frames).

## Open Questions (waiting on Joi)
- **Q1:** Ship DBML-lite shorthand inside PR 3 alongside structured JSON (recommended) or start JSON-only?
- **Q2:** Auto-retry once with +20% gutter spacing on a canvas lint before failing exit 1 (recommended) or hard-fail on first lint?
- **Q3:** Keep legacy HTML table fallback in `build_share.py` when `model.diagram` is omitted while directing new `/system-design` runs to emit `er-schema` SVGs (recommended), or emit a stderr warning too?

## Scope
8 EARS acceptance criteria in `tdd.html#requirements` (`REQ-1`..`REQ-8` once `write_packet.py` runs) covering: 15-format parity, offline Ajv `--check` exit 2, zero-lint / `growY == 0` rendering, Sindri dark palette parity, DBChart row-anchored crow's-foot ER routing, `build_share.py` `model.diagram` SVG embedding with legacy fallback, mixed `.mmd`/`.diagram.json` `packet.json` indexing, and CI link + voice line-cap guard. Status: waiting on approval.

## TDD Notes
- `tdd.html` passes `verify_page.mjs --checks-only` with 0 findings (30 paragraphs, longest 61 words, 4 visuals for 8 sections, all reading-flow tables <= 5 cols and wrapped in `.plate.scroll`).
- `share/story.json` passes `build_share.py --check` with 0 errors, 0 history markers, `user_facing: false`, and 4 visual slides across 13 deck slides.
- `diagrams/*.mmd` passes `draw_diagrams.mjs --check` (all <= 12 nodes).

## Tracker
Not created yet (waiting on owner approval per `skills/system-design/SKILL.md:119`).

## Decisions taken while building (Track C)
- **Q1 answered:** `er-schema` is JSON-only in v1. A DBML-lite parser is a second input format with its own grammar to test, and nothing reads DBML today. The `dbml` key stays in the schema as reserved and ignored.
- **Q2 answered:** a canvas lint or growY triggers one retry with text estimates 20% wider, then exit 1 with nothing exported (`draw_diagrams.mjs`, PR 2).
- **Q3 answered:** `build_share.py` keeps the table cards when `model.diagram` is absent and says nothing about it; PR 4 tells new `/system-design` runs to emit `er-schema` SVGs.
