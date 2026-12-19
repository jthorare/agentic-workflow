# Diagram formats (shared)

The one list of diagram formats for `/system-design`, `/officeHours`, `/archReview`, `/syncDocs`, `/bugFixOrchestrator` and PR bodies. Draw with `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design/scripts/draw_diagrams.mjs`. The machine-readable copy is `diagram-formats.json`; the spec schema is `schemas/diagram-spec.schema.json`. `scripts/check-diagram-specs.mjs` fails when the three drift.

## No default flowchart

Do not reach for a flowchart. Pick the format by the question the reader asks, using the table below.

1. Write the reader's question in one sentence ("what waits in the queue?", "which tables change?").
2. Find the row whose "Question" matches. Use that format.
3. Use a flowchart (`.mmd`, `flowchart` or `stateDiagram-v2`) only for branching control flow or a state machine. Nothing in the 15 rows fits that case.
4. When two rows fit, use the one in "Use when" that names your data. Split the picture into two diagrams before you mix formats.

## The 15 formats

| Format | Question | Use when | Avoid when |
|---|---|---|---|
| `calendar` | What happens on which day? | A rollout, soak window, freeze or cron schedule over days, weeks or months. | The order matters but the dates do not (use swimlane-timeline). |
| `queue` | What waits, how deep is it and where does failed work go? | A work queue with a WIP cap, depth, a retry path or a dead-letter lane. | The thing is a one-shot pipeline with no waiting (use swimlane-timeline or sequence-rail). |
| `bar-chart` | Which is bigger and by how much? | Comparing 2 to 12 numbers: counts, durations, sizes, costs. | Values are parts of one whole (pie-chart) or change over time (line-chart). |
| `line-chart` | How does it change over time and where does it cross a limit? | A metric over ordered points: latency p50 and p95, queue depth, error rate, with an optional threshold. | Fewer than 3 points, or categories with no order (bar-chart). |
| `pie-chart` | How is one total split? | 2 to 7 parts of one whole: traffic split, cost split, time split. | More than 7 parts, parts that do not sum to a whole, or exact comparison (bar-chart). |
| `quadrant` | Where does each option sit on two axes? | Effort against impact, risk against likelihood, build against buy: a 2x2 with plotted items. | One axis only (bar-chart), or more than 14 items. |
| `swimlane-timeline` | Who does what, in which order, in parallel with whom? | Parallel waves, worktrees, teams or services over ordered time ticks. | Exact dates matter (calendar) or the steps are one actor's list. |
| `sequence-rail` | What message goes from which actor to which, in what order? | A request or event path across 2 to 6 actors, with replies and timed windows such as a debounce. | One actor only, or the shape of the data matters more than the order (er-schema). |
| `before-after-split` | What was it and what is it now? | One change shown as two panels: a behavior, a layout, a flow, a cost. | There is no real before (use anatomy-callout), or the change spans many steps (swimlane-timeline). |
| `layered-stack` | What sits on top of what? | Layers of a system: UI, API, domain, storage. Each layer lists its parts. | Components call each other in both directions across layers (sequence-rail). |
| `er-schema` | Which tables exist, what columns, and how do they relate? | Tables, columns with PK, FK, UK, NN and IDX badges, new and changed status, and foreign keys with cardinality. | Fewer than 2 tables with no relation (a list will do), or objects with no stored shape (layered-stack). |
| `concentric-rings` | What is the core and what surrounds it? | Blast radius, trust zones, scope of a rollout, core to periphery. | Layers are strictly ordered with no core (layered-stack). |
| `funnel` | How much is lost at each step? | Stages where each is a subset of the last: signup, activation, retention; CI stages that filter. | Stages loop back or branch (flowchart for control flow only). |
| `heatmap-matrix` | Which cell of a grid is strong or weak? | Rows against columns with a 0 to 1 value: test coverage per area, risk per feature, who owns what. | Fewer than 4 cells, or the numbers matter more than the pattern (bar-chart). |
| `anatomy-callout` | What are the parts of this one thing? | One artifact (a config file, a payload, a PR body, a UI card) with numbered pins that explain its lines. | No single artifact to point at (layered-stack). |

## Spec file

A format diagram is one `<key>.diagram.json` file next to the `.mmd` files in the packet's `diagrams/` folder. The file holds `format`, `title`, an optional `subtitle` and `theme`, and the payload keys of its row (see `payload_keys` in `diagram-formats.json`). Roles are `blue` (primary or new), `violet` (flagged), `green` (outcome), `red` (alert) and `grey` (existing or context).

Check a spec without the tldraw app:

```bash
node "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/scripts/check-diagram-specs.mjs" <file-or-dir>...
```

Exit 0 means every spec is valid. Exit 2 means a spec has a fault: the line names the file and the JSON path, or the dangling reference.

`er-schema` reads JSON only in v1. Agents leave the `dbml` key out. A wire leaves the foreign-key row and enters the primary-key row it points at. A `1:1` wire has a bar at both ends. A `1:N` wire has a bar at the parent and a crow's foot at the child. A `0..1:N` wire has a circle and a bar at the parent. An `M:N` wire has a crow's foot at both ends.

A `/system-design` share story shows the SVG with `model.diagram` (`skills/system-design/templates/share-story.md`).

## Lint invariants

Every rendered diagram holds these. A diagram that breaks one is not exported.

- `growY` is 0 on every shape: no text spills out of its box.
- `helpers.getLints()` returns an empty list: no overlapping text and no shape outside its frame.
- Colors come from the Sindri dark palette by role.
- One idea per diagram: at most 12 nodes, 14 tables, 14 items.
