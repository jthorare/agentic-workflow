---
aw-doc: 1
id: tldraw-diagram-format-registry-tdd
kind: tdd
title: "Tldraw Diagram Format Registry & DBChart-Grade ER Schema Diagrams"
status: draft
generated: write_packet.py
source-sha256: 7427bfd14f48ea89d2e3205a1ed015ee20cd80e3dbcf8c5dddd3ea5c3791df50
repos: [jthorare/agentic-workflow]
---

# Tldraw Diagram Format Registry & DBChart-Grade ER Schema Diagrams

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Two coupled bottlenecks force flowcharts and cramped HTML schemas

See [tdd.html#problem](tdd.html#problem).

## Fifteen visual formats and the No Default Flowchart rule

See [tdd.html#registry](tdd.html#registry).

## DBChart-grade ER schema diagrams replace inline HTML tables

See [tdd.html#er-schema](tdd.html#er-schema).

## Native spec rendering and zero-lint pipeline

See [tdd.html#pipeline](tdd.html#pipeline).

## Acceptance criteria and guidance rollout

See [tdd.html#requirements](tdd.html#requirements).

## PR order and closing sweeps

See [tdd.html#prs](tdd.html#prs).

## Open questions and locked decisions

See [tdd.html#questions](tdd.html#questions).

## Phases

### Ph1 Canonical 15-format diagram registry and JSON schema

### Ph2 Modular .diagram.json renderers in draw_diagrams.mjs and write_packet.py

### Ph3 DBChart-grade er-schema renderer and build_share.py model upgrade

### Ph4 Update agent voice, skills, and CI guard to use the 15-format registry

### Ph5 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph6 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** The registry shall define exactly 15 non-flowchart visual formats with matching IDs across markdown documentation, JSON catalog, and JSON Schema.
- **REQ-2** When draw_diagrams.mjs --check validates a malformed .diagram.json spec or a dangling ER foreign key, the script shall exit with code 2 without requiring a running tldraw instance.
- **REQ-3** When draw_diagrams.mjs renders any of the 15 registered formats against tldraw, the layout engine shall enforce growY == 0 and zero helpers.getLints() findings before exporting the SVG.
- **REQ-4** Where dark mode is selected (the default), draw_diagrams.mjs shall remap tldraw role strokes and semi-fills to Sindri dark tokens identically for both .mmd and .diagram.json diagrams.
- **REQ-5** When an er-schema spec declares tables, column badges, and foreign-key refs, the renderer shall anchor orthogonal crow's-foot connectors directly to the source FK row and target PK row without overlapping table text.
- **REQ-6** When a share/story.json model section provides a diagram object, build_share.py shall inline the rendered ER SVG into both tdd-share.html and deck.html while preserving byte-identical builds for legacy tables-only stories.
- **REQ-7** When write_packet.py indexes a packet containing mixed .mmd and .diagram.json files, the manifest shall record every diagram and map its exported SVG into the matching section entry.
- **REQ-8** If any skill or voice file references draw_diagrams.mjs without linking to skills/_shared/diagram-formats.md, or if config/voice/reply.md exceeds 60 lines, CI shall fail with exit code 1.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | `node scripts/check-diagram-specs.mjs` validates `schemas/diagram-spec.schema.json` compiles under Ajv2020 with zero schema errors. | Ph1 |
| TP-2 | `check-diagram-specs.mjs` confirms all 15 valid format fixtures pass schema validation and all 4 malformed fixtures fail with exit 1 when expected verdict is inverted. | Ph1 |
| TP-3 | `check-diagram-specs.mjs` confirms `skills/_shared/diagram-formats.json` and `skills/_shared/diagram-formats.md` declare the exact same 15 format IDs as `schemas/diagram-spec.schema.json`. | Ph1 |
| TP-4 | `bash scripts/tests/system-design-diagrams.test.sh` passes all existing `.mmd` tests plus new `.diagram.json` `--check` and stub-server dark remap tests. | Ph2 |
| TP-5 | `node skills/system-design/scripts/draw_diagrams.mjs --spec tests/fixtures/diagram-specs --check` exits 0 for all valid fixtures and exits 2 for every malformed fixture. | Ph2 |
| TP-6 | `bash scripts/tests/system-design-packet.test.sh` confirms `write_packet.py` populates `packet.json["diagrams"]` and `sections[].diagrams` for mixed `.mmd` and `.diagram.json` packets. | Ph2 |
| TP-7 | Live tldraw smoke check renders 1 fixture per renderer module and confirms `lints: []` and `growY == 0` on every shape. | Ph2 |
| TP-8 | `bash scripts/tests/system-design-diagrams.test.sh` verifies DBML-lite parser round-trip, `--check` rejection of dangling `ref` columns (exit 2), and stub-server `er-schema` rendering with zero lints. | Ph3 |
| TP-9 | `bash scripts/tests/system-design-share.test.sh` verifies `model` with `diagram` inlines `diagrams/schema.svg` in `tdd-share.html` and `deck.html` and keeps legacy `share-story.example.json` green. | Ph3 |
| TP-10 | Visual review on a 6-table live tldraw ER diagram confirms aligned `PK`/`FK`/`UK`/`NN`/`IDX` pills, zero connector crossings over text, `growY == 0`, and crisp legibility at both 1280 px desktop and 390 px phone viewports. | Ph3 |
| TP-11 | `bash scripts/check-diagram-registry.sh` exits 0 across the entire repo and confirms `config/voice/reply.md` line count <= 60 lines. | Ph4 |
| TP-12 | `bash scripts/tests/check-diagram-registry.test.sh` verifies both passing and failing fixtures. | Ph4 |
| TP-13 | `bash scripts/check-skills-toolkit.sh && bash scripts/check-skill-requires.sh` pass with zero regressions after editing the 7 skill/shared files. | Ph4 |
| TP-14 | `scripts/ci/bash-tests.sh` passes end to end. | Ph4 |
| TP-15 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph5 |
| TP-16 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph6 |
