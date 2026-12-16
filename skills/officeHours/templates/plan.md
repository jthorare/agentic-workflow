# Template: plan.md

officeHours Step 7.5 writes `plan.md` from this template: the one-page handoff every plan-stage skill reads first.

```markdown
---
aw-doc: 1
id: {doc-id}
kind: plan
title: "Plan: <feature title>"
status: draft
repos: [{owner/name}]
---

# Plan: <feature title>

**Generated:** <ISO date> by officeHours
**Feature dir:** plans/<feature>/

## ROI and data-analysis plan
<the five parts of the shared ROI plan, in order: the bet, metrics, sources, dashboard shape, where the numbers live.
Start the metrics from product.md's Success Metrics. A plan only: nothing runs against production data.>

## TL;DR
<2-3 sentences capturing the feature in plain English>

## Problem
<from product.md — the why>

## Approach
<from engineering.md — the how>

## User experience
<from design-brief.md — the look/feel>

## Open questions
<bullet list — anything ambiguous>

## Sources consulted
<Provenance of external grounding: every planning doc, external reference (URL or
file path), and fetched URL actually read during Step 2 — one bullet each,
with what it contributed. If none: `None.`>

## Domain documents
- [Product](product.md) — owner: product
- [Engineering](engineering.md) — owner: engineering
- [Design brief](design-brief.md) — owner: design
- [Tasks](TASKS.md) — owner: tech lead

## Next steps
- `/autoplan` — fan out reviews across all 5 lenses in parallel
- `/productReview --mvp` — standalone product lens
- `/archReview` — standalone engineering lens
```
