---
name: system-design
description: "Use when asked to write a system design for a project or ticket: an engineering page (schema, PR order, risks), a shareable TDD and eng-review deck, a product and design page, diagrams, mockups and one running record of the owner's decisions. Writes a packet folder. Not for reviewing an existing design (archReview), one spec doc (officeHours) or a bug (rootCause)."
argument-hint: "[ticket-or-project] [--personas engineering,product-design,...] | --revise <packet-dir> [--findings <file>]"
allowed-tools: Bash(git *), Bash(mkdir *), Bash(SHARED_DIR=*), Bash(source *), Bash(python3 *), Bash(node *), Read, Write, Edit, Glob, Grep, Skill, AskUserQuestion, Agent
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

**Writing rules:** write every doc, spec and PR body this skill makes in the toolkit's plain style, `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/config/packs/style/plain/voice.md`: short sentences, one term per meaning, steps as numbered lists, and a tldraw diagram where a picture explains it better.

<!-- design-preamble -->
**Design context:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_design-preamble.md` and follow it before continuing. Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_design-preamble-extended.md` (component inventory, pipeline overview).

# System Design

One run turns a project into a status doc (the source of truth), one page per persona, a shareable TDD and the deck that presents it, mockups, and diagrams. Pages are plain HTML so they can be shared without a build step.

**Prerequisites (checked in Diagrams and Style and build, not before):** `python3` (stdlib only); Node 20+; the tldraw offline app running (diagrams); Playwright installed in some directory's `node_modules` (page verification, passed as `--playwright-root`). If one is missing, say which step it blocks and **Ask the user**; do not skip the step. A missing `design-tokens.json` is not a prerequisite: the pages fall back to Sindri's tokens (Style).

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"          # sets REPO_SLUG, AW_DIR
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design"
bash "$SHARED_DIR/require-scripts.sh" "$S" scripts/build_prs.py scripts/build_share.py scripts/write_packet.py scripts/lint_mission.py scripts/packet_cards.py scripts/draw_diagrams.mjs scripts/tokens_to_css.py scripts/apply_doc_style.py scripts/build_page.py scripts/verify_page.mjs scripts/legibility.mjs || exit 3
SD="$AW_DIR/system-design/<slug>"          # one folder per design = the packet (layout below)
mkdir -p "$SD"/{prs,diagrams,mockups,shots,share}
```

If the block ends at the `require-scripts.sh` line (exit 3), the toolkit checkout is older than this skill. A `No such file or directory` line for `require-scripts.sh` itself means the same thing: the toolkit is older. Stop: write nothing, quote the lines it printed and go to the [Result block](#result-block) with them as the `summary`.

If the user names another deliverables folder (a notes vault, a docs dir), use it for `$SD` instead. Never write deliverables into the code repo unless asked.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Inputs

- **Subject:** a ticket or project from the project's tracker, plus any brief. Read the ticket's decisions and the owner's replies first; never re-ask what they already answered. Reach the tracker through whatever the project provides (an MCP server or CLI named in `AGENTS.md`); if there is none, ask the user to paste the ticket.
- **Code and surfaces:** Start with Sindri context whenever the `sindri` MCP server is registered for the repo: call `mcp: sindri/context_lenses`, `context_query`, and `context_neighbors` first to seed the surface map (skip only if Sindri reports the repo has no published map or returns empty anchors, and note that in `status.md`), plus read the repo's `AGENTS.md`. Sindri output is a lead, not a verdict: reconcile it against a hand map of readers, writers and screens read from the remote default branch (`git fetch`, then `git show origin/<default>:<path>`), never a stale checkout.
- **Data:** read-only counts from whatever read access the project documents (`AGENTS.md` or its rules). Writes are out of scope. If none is documented, say so in the status doc and ask the user rather than guessing sizes.
- **Style:** the repo's `design-tokens.json` and `.impeccable.md` from `/design-language` (see `_shared/design-artifact-paths.md`), or the tokens file the repo's `AGENTS.md` points to. They layer on top of the default look, Sindri's dark tokens in `$S/assets/sindri-tokens.json`. With no tokens file in the repo, use the Sindri tokens and carry on; do not stop to run `/design-language`, and the "No design language found" stop in the design preamble does not apply to this skill.

## The packet

`$SD` is a fixed layout. `/system-design-video` reads it directly, so keep these names:

```
$SD/
  packet.json            manifest: slug, title, personas -> page, diagrams -> mmd/svg, sections in TDD order with anchors, prs, cards
  doc.md                 the design-doc convention, generated from packet.json by write_packet.py (sections, Ph<n> per PR then the two closing sweeps, REQ-<n> per EARS criterion, TP-<n> per PR test row and sweep exit check)
  tdd.html               engineering page; PR cards + deep-dive dialog at its PR-order section
  share/story.json       the shareable TDD's story: the one source of tdd-share.html and deck.html
  tdd-share.html         shareable TDD: the pre-read engineers get as a link (build_share.py)
  deck.html              eng-review deck: the same story as slides, presented live (build_share.py)
  product-design.html    product + design page (or <persona>.html, one per extra persona)
  status.md              the one living doc
  diagrams/<key>.mmd     mermaid source, one per diagram (+ colors.json, optional)
  diagrams/<key>.svg     drawn by draw_diagrams.mjs from the .mmd
  prs/pr-NN.md           one deep dive per PR (shape: templates/pr-cards.md; stage keys deps, writes, size, merge_suggest + Proof of Completion)
  plan/tasks.json        stage graph in TaskPlan shape, generated by write_packet.py from prs/pr-NN.md when stage keys are present
  plan/mission.json      mission goal, stage card paths and mergeSuggest (me|auto), generated by write_packet.py
  plan/decisions.json    owner D-decisions extracted from status.md, generated by write_packet.py
  mockups/ shots/        working files
```

`packet.json`, `doc.md` and `plan/*.json` are written by `scripts/write_packet.py` from what is on disk (step 12); never hand-edit them.

## Personas

One page per persona, each answering that persona's question. Default two; add more by asking who turns the feature on, acts on it, or is told about it, then merge pages that would say the same thing.

| Persona | Page | Question it answers | Shape |
|---|---|---|---|
| Engineering | `tdd.html` | Is this buildable and safe to ship in order? | An executive summary on the first screen, then the ROI and data-analysis plan (`<section id="roi">`); open questions; product decisions; design needed; formula or rules; schema with example rows; services (repo / facade, read -> plan -> publish where the project uses that split); architecture; blast radius; PR order, closing with the performance sweep and the bug sweep; gotchas; scope; failure modes; rollout; risks. One card per PR opens a `deep dive` (code changes as `path:line`, Sindri graph context, screenshots of the pages it touches). Diagrams as linked figures. |
| Engineering, shared | `tdd-share.html` + `deck.html` | What is this design, and what do you need from my review? | Built from `share/story.json` (shape: `templates/share-story.md`). A cold reader's story: hero with stats, the problem today, five whys with `path:line` evidence, the fix (thesis, 2-4 pieces, not building / building instead), a step-through walkthrough, a clickable lifecycle, before/after, the data model (new tables beside the ones they join), diagrams, locked decisions, build slices with done-means and open questions, then the asks. Several parts become chapters of one page. **Current answer only**: no addenda, no superseded items, no change notes. The deck is the same story, ending on the asks. Required on every run. |
| Product + design | `product-design.html` | What are we deciding, and what will it look like? | Designs first (mockups), how the functions work with one numeric example, surfaces-to-design table + gallery of today's screens, product questions with options, decisions list. Self-contained: images inlined. |
| (add: ops, support, ...) | own page | that persona's question | start from `$S/templates/page-skeleton.html` |

## Two layers: the narrative and the code spec

A person reads `tdd.html` top to bottom; an agent builds from the code spec. Keep the two apart.

- **The narrative** is the reading flow of `tdd.html`. It holds plain words and paragraphs of 80 words or fewer. Each idea gets one worked example with real numbers. Diagrams stay focused; tables have 6 columns or fewer.
- **The code spec** is the dense reference: `path:line` lists, full SQL DDL, raw ROI queries, TLC invariant tables, review closure tables. It goes in the PR card (`prs/pr-NN.md`, opened from the PR section) or in a `<details class="deep-ref">` under the section it backs. Never put it inline in the reading flow.
- **The first screen** is the executive summary (`<header class="exec">` in `templates/page-skeleton.html`): the problem in 2 sentences, the thesis, 3-4 stat cards, one overview diagram and the open decisions.
- **The section nav** (`<nav class="toc">`) lists every section; it sits beside the page on a desktop and on top on a phone.

`verify_page.mjs` checks the narrative. It flags a paragraph over 80 words and a table over 6 columns. It flags a paragraph of 12+ words with more than 25% of its words in `<code>`. It flags a page with fewer than 1 visual per 2 sections. Text inside `<details>` or a `<dialog>` is exempt. `tdd.html` carries the current design only, the same as the story: a later round rewrites the page, and `status.md` keeps the history.

## Delegation

This skill is a thin orchestrator: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/thin-orchestrator.md` says what stays in the main session and what a subagent returns. The main session keeps the owner decisions, the narrative and the final packet check. Three steps go to subagents, each writing one result file under `$SD/`:

1. **Surfaces and counts (steps 1-2).** **Dispatch in parallel** (tier: fast) one mapper per area: data, services, screens. Each writes `$SD/map-<area>.md` with readers, writers, screens, Sindri hits, query text and counts. The main session reconciles the maps into `status.md`.
2. **PR cards (step 5).** **Dispatch in parallel** (tier: default) one writer per PR. Each writes `prs/pr-NN.md` from `templates/pr-cards.md`. The main session reads each card's summary and rollback box, then runs `build_prs.py`.
3. **Render and screenshot review (step 11).** **Spawn a subagent** (tier: default) that runs `verify_page.mjs` on every page and reads every screenshot. It writes `$SD/shots/review.md`. The main session fixes the pages and reruns the reviewer until it is clean.

Each answer has the thin-orchestrator shape: a verdict, the result file's absolute path and at most 5 lines.

## Process

Each step writes to `$SD/status.md`, the one living doc. Sections: surfaces, counts, decisions, scope, TDD notes, tracker. Never start a second status doc.

The map opens and closes the same way on every run:

- **First section: the ROI and data-analysis plan.** Write it from `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/roi-analysis.md` as the TDD's first section, `<section id="roi">`. It is a plan only: nothing runs against production data, and measured values stay under `$AW_DIR/roi/<slug>/`.
- **Last two phases: the performance sweep, then the bug sweep.** `write_packet.py` adds both to `doc.md` after the last PR phase, each with its exit check (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/closing-sweeps.md`). The project is not done until both exit checks pass.

1. **Surfaces.** Sindri output plus the hand map, reconciled. Record which found what. The mappers run as subagents ([Delegation](#delegation)).
2. **Counts.** Read-only queries that size every claim (rows, tenants, cells). Keep the query text next to the doc.
3. **Decisions with the owner.** **Ask the user** one decision at a time: background, the gap, a concrete example with real numbers, options in words. Record the answer in their words under the next D-number (re-read the file for the max first; sessions add concurrently). Stop asking if they reject the question.
4. **Scope.** Acceptance criteria in EARS form. Mark "waiting on approval" until approved.
5. **TDD.** Engineering page from the approved scope, started from `templates/page-skeleton.html`: the executive summary, then the ROI plan; PR cards last. Follow [the two layers](#two-layers-the-narrative-and-the-code-spec). Draft one `prs/pr-NN.md` per PR in parallel subagents (summary, `path:line | change` table, Sindri graph context, tests, `## Proof of Completion`; `templates/pr-cards.md`); fill `deps:` (card numbers this PR builds on, empty for wave 1), `writes:` (repo globs or `new: <path>`), `size:` (`XS|S|M|L|XL`), optional `merge_suggest:` (`me|auto`), and `## Proof of Completion` with `### Objective` (required: deterministic command, test suite, benchmark budget, or real-app verification `pack.json` at HEAD) and `### Subjective` (optional: only when human visual/UX judgment is genuinely needed). Put `<!-- PR-CARDS -->` in the PR-order section and run `python3 -I "$S/scripts/build_prs.py" "$SD/tdd.html" "$SD/prs" [--shots shots.json]`. It writes milestone-grouped cards (number, title, one-line change, rollback box, `"Open the deep dive"`) and one shared dialog; click a card in the rendered page to confirm it opens. Under the cards, name the two closing sweeps, their exit checks and the budgets the performance sweep reads. Never write a sweep as a `prs/pr-NN.md` card.
6. **Shareable TDD and deck.** Once the TDD is approved, write `$SD/share/story.json` from `templates/share-story.md` (example: `templates/share-story.example.json`) and run `python3 -I "$S/scripts/build_share.py" "$SD"`. Distil, don't copy: the reader is an engineer outside the work, reading cold before an eng review. Fold every later round (review fixes, re-scopes, owner feedback) into the current answer; the story never says what changed or when, `status.md` does. A design with several parts is one story with a chapter per part. Put what the review must decide in `asks`, with your recommendation in its `notes`. `--check` validates it now; the pages are built in the style pass, once the diagrams and `doc-style.css` exist. Rebuild after any change to the TDD or the decisions, so the pages never lag the design.
7. **Product + design page.** Mockups first.
8. **Mockups.** Build only from the project's real components and tokens (**Invoke skill** `design-mockup-web` for the HTML). Render each beside a real screenshot of the same screen and compare before showing anyone. Reuse filters and creation flows that already exist; never re-mock them.
9. **Diagrams.** Next section.
10. **Style pass.** **Invoke skill** `design-refine` on each hand-written page (skip it when the repo has no tokens file or `.impeccable.md`; the Sindri default needs no refine pass), then re-apply the style and build the shareable TDD and deck (below). Their look lives in `templates/share-base.css` and `deck-base.css`; never hand-edit the generated files, they are rewritten on every build.
11. **Verify.** Render every page, `tdd.html` and the deck included. Each needs 0 broken images, no horizontal scroll at 390px and clean legibility checks. No deck slide may overflow its 16:9 frame. A subagent runs `verify_page.mjs` and reads every screenshot ([Delegation](#delegation)); read its review and open slides of each kind yourself. Fix a legibility finding in the page: split the paragraph, move the spec into a deep-ref or a PR card, add a diagram. Pass `--warn-only` only for a page with no screen and no flow to draw, such as a text appendix, and say so in `status.md`. The script gives metrics; the metrics are not the review.
12. **Packet.** `python3 -I "$S/scripts/write_packet.py" "$SD" --slug <slug> --title "<title>" [--repo "$(gh repo view --json nameWithOwner -q .nameWithOwner)"]` after the last page and diagram change (omit `--repo` when that `gh` call fails); open `packet.json` and check every path exists. When PR cards declare stage keys (`deps`, `writes`, `size`, optional `merge_suggest`), `write_packet.py` validates the stage graph with `scripts/lint_mission.py` (no cycles, no unknown cards, no two unordered stages sharing a write path, and every stage declaring `Proof of Completion` objective criteria), writes `plan/tasks.json`, `plan/mission.json` and `plan/decisions.json`, and records them in `packet.json` (run `python3 -I "$S/scripts/lint_mission.py" "$SD"` any time to re-check). A packet whose cards omit stage keys writes no `plan/` files and stays valid; a mixed packet where only some cards declare them is refused with the incomplete cards named. It also writes `doc.md`, the design-doc convention (`docs/conventions/design-docs.md`): generated from `packet.json`, so hand edits are lost on the next run and show as `SND-LIB-017`. EARS criteria are read from `tdd.html` (a list item or table cell that starts with When, While, Where, If or The and holds "shall"), test rows from each card's `## Tests` list or table. Its id is `<slug>-tdd`. Its phases end with the performance sweep and the bug sweep. A warning that the first section is not `<section id="roi">` means the ROI plan is missing or out of place: fix the TDD and rerun. Then run "The check" from `_shared/design-doc-front-matter.md` with `OUT="$SD/doc.md"`; an error there is fixed in the packet (or the card), then rerun this step.
13. **Tracker last.** Create issues only after the owner approves scope and pages, in whatever state the project's tracker uses for "not started".
14. **Cards, only when the person or the card's notes ask for them.** Read your own board card (`mcp: sindri/board_card_get`) for its board id (when you know no card of yours, ask the person for the board id), run `python3 -I "$S/scripts/packet_cards.py" "$SD" --board <board id>`, and report the printed lines. New cards go to the board's first column; start none of them: a person starts each wave.

## Revision mode

Run it when a later round changes an existing packet: `/autoplan` findings, review comments, or new owner decisions. Enter it with `/system-design --revise <packet-dir> [--findings <file>]`; `/autoplan` calls it this way with its accepted fixes in the findings file. A revision changes the packet in place and never starts a second one.

1. **Read the round.** Read the findings file (or the new decisions in `status.md`) and the current `tdd.html`, `share/story.json` and `prs/`.
2. **Route each finding to its layer.**
   - A code-level fix (a `path:line`, a query, a test) goes in its `prs/pr-NN.md` card or a deep-ref.
   - An architecture, schema or UI change rewrites the narrative section and redraws the diagrams and mockups it touches (`draw_diagrams.mjs --only <key>`).
   - A new owner answer gets the next D-number in `status.md`, then goes into the pages.
3. **Rewrite, don't append.** Rewrite each changed section of `tdd.html` and the story as the current answer. Delete what the round made wrong. No patch blocks, no "updated" notes, no addenda; the build refuses history markers in the story.
4. **Prune the visuals.** Remove a diagram, mockup or screenshot that shows the old design; redraw it or delete its file and its embed.
5. **Write "What changed since the last review"** at the top of `status.md`: 10 bullets at most, each one change in plain words. Copy the same bullets into the `<details class="review-banner">` at the top of `tdd.html`, below the summary. A reviewer of round N reads it in 60 seconds instead of the whole page.
6. **Rebuild everything derived:** `build_prs.py`, the style pass and `build_share.py`, `write_packet.py`, then `verify_page.mjs` on every page (step 11).
7. **End with the Result block:** Revision mode still finishes with [Result block](#result-block) — under `AW_RESULT_SKILL=system-design`, write the full JSON (`skill`, `slug`, `packet_dir`, `status_doc`, `artifacts`, `summary`) to `AW_RESULT_FILE`, never a plain `status: ok` summary alone.

## Diagrams

Uses the tldraw offline app (`./setup.sh` installs it; the app's Develop -> Install Agent Skills step adds the `tldraw-offline` skill). The app must be running, so its `server.json` exists. `draw_diagrams.mjs` looks for it at `~/Library/Application Support/tldraw/server.json` on macOS and `${XDG_CONFIG_HOME:-~/.config}/tldraw/server.json` elsewhere; set `TLDRAW_SERVER_JSON` if yours is somewhere else.

1. One mermaid file (or `.diagram.json` spec, see below) per diagram in `$SD/diagrams/` (`flowchart TB|LR`, `stateDiagram-v2`), 12 nodes at most. Split a bigger picture into focused diagrams: a system overview, a worked data flow, a state lifecycle and the PR order. The PR order is `pr-dag.mmd`; the share story's build plan shows its `pr-dag.svg`. Prefer top-to-bottom when a graph is wide. Optional `colors.json`: `{ "<diagram>": [["node text substring", "blue"], ...] }`, first match wins, default grey. Roles: blue = new or primary, violet = flagged or secondary, green = outcome, red = alert, grey = existing context.
2. Draw:

```bash
node "$S/scripts/draw_diagrams.mjs" --spec "$SD/diagrams" --out "$SD/diagrams" --name "<slug>-diagrams" [--only key] [--theme dark|light]
```

A diagram over 12 nodes stops the run with exit 3 before anything is drawn; `--check` runs only that count, without tldraw. Split the diagram. Raise the cap with `--max-nodes N` only for a diagram that must show every node, and say why in `status.md`.

Diagrams are exported dark by default (`--theme light` for the old look): the SVG comes from tldraw's `darkMode` export option, and the colors tldraw reports for each role are swapped for Sindri's, so they sit on the dark pages. It creates your own tldraw doc (`POST /api/docs/create`; never edit another session's doc), one page per diagram, clears and redraws on rerun, forces sans font, solid strokes, semi fill and a transparent background, runs the canvas lints, saves, and writes `<key>.svg`. Fix reported lints (overlapping text) by shortening labels or splitting the diagram, then rerun.
3. Embed as `<figure class="shot diagram"><img src="diagrams/<key>.svg" alt="..."></figure>`: linked in the TDD, inlined in the shareable page.
4. Render each SVG to an image and read it. A diagram nobody looked at is not done.

**Pick the format first.** A flowchart is never the default. Choose one of the 15 formats from the question the picture answers (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md`). A non-flowchart format is a `<key>.diagram.json` spec in `$SD/diagrams/` instead of a `.mmd`; `draw_diagrams.mjs --check` validates it. An ER schema can go in the share story as `model.diagram` (`templates/share-story.md`).

## Style and build

```bash
TOKENS=design-tokens.json; [ -f "$TOKENS" ] || TOKENS="$S/assets/sindri-tokens.json"   # no repo tokens: the Sindri default
python3 -I "$S/scripts/tokens_to_css.py" "$TOKENS" "$SD/doc-style.css"   # prints tokens it could not map
python3 -I "$S/scripts/apply_doc_style.py" "$SD/tdd.html" "$SD/doc-style.css"          # rerunnable
python3 -I "$S/scripts/build_page.py" "$SD/product-design.src.html" "$SD/product-design.html" "$SD/doc-style.css"
python3 -I "$S/scripts/build_share.py" "$SD"                    # tdd-share.html + deck.html from share/story.json; --check validates only
node "$S/scripts/verify_page.mjs" "$SD/tdd.html" "$SD/shots" --playwright-root <dir whose node_modules has playwright>
node "$S/scripts/verify_page.mjs" "$SD/tdd-share.html" "$SD/shots" --playwright-root <dir whose node_modules has playwright>
node "$S/scripts/verify_page.mjs" "$SD/deck.html" "$SD/shots" --playwright-root <dir whose node_modules has playwright>
node "$S/scripts/verify_page.mjs" "$SD/product-design.html" "$SD/shots" --playwright-root <dir whose node_modules has playwright>
```

- The default look is Sindri's: near-black canvas, Inter and JetBrains Mono, a 12px panel radius, violet for flagged, green for outcome, orange for needs-attention, red for alert. `assets/sindri-tokens.json` holds the values, copied from the Sindri app's theme; the base CSS carries the same values as its fallbacks, so a page looks right even with no tokens step. Pass `$S/assets/sindri-tokens.json` as the tokens file when the repo has none. A repo's own tokens replace Sindri's value by value, so a repo that defines only an accent keeps Sindri's dark canvas.
- `tokens_to_css.py` maps `color.*`, `font.*`, `radius.*` tokens onto the semantic variables in `templates/doc-base.css`. For any it lists as unmapped, the page keeps Sindri's value; ask the user only if that value would clash with their brand. Do not invent brand colors.
- Exit codes: the Python scripts exit 0 on success and 1 with a message on bad arguments, a missing image, a missing style marker or unmatched markers; `draw_diagrams.mjs` exits 0 when every diagram is drawn, 2 on bad arguments, 1 on an API error, 3 on a diagram over the node cap; `verify_page.mjs` exits 0 clean, 1 on a finding (a legibility finding, a broken image, horizontal scroll, an overflowing slide), 2 on bad arguments.
- `build_share.py` exits 0 when both pages are written and 1 with every problem listed: a missing field, a list or text over its limit, a history marker, a missing image, a user-facing story with no screen in it. It layers the project tokens from `$SD/doc-style.css` (or `--style`) on `templates/share-base.css` (+ `deck-base.css` for the deck), so run `tokens_to_css.py` first. The deck: arrow keys or space to move, `N` speaker notes, `P` presenter window (current, next, notes, timer), `F` full screen, `#N` deep-links a slide, print gives one slide per page.
- A story sets `user_facing: true` when the design changes a screen; then a problem section needs an image or html, or the story needs a walkthrough (`templates/share-story.md`).
- `build_page.py` inlines every `<img>` as a data URI and fails on a missing image.
- `verify_page.mjs` checks legibility first (`scripts/legibility.mjs`), then renders at 1280 and 390px. The visual floor on `tdd.html` and persona pages is 1 visual per 2 sections. On `tdd-share.html` it is 1 per 4 sections. In the deck, 1 slide in 4 holds a visual. `--checks-only` runs the legibility checks without a browser.
- Start new pages from `templates/page-skeleton.html`. A generic sketch of a full run is in `references/example-run.md`.

## Rules

- Block on product questions; never carry on with a guessed default. Only the owner's words get a D-number; your defaults and Sindri's picks are labeled as such.
- Ask only what changes the build. Answer speculative edge cases yourself from the code and the TDD's risks.
- Schema: foreign-key columns with CHECK constraints over join tables or synced subject keys; show example rows.
- New tables: each one states why a column (usually a foreign key) on an existing table can't hold it. The default is the column; a new table without that reason is a defect. Bad: an `order_tag` link table for "one tag per order" when `orders.tag_id` does it.
- Source tags: every number, limit and rule in the TDD ends with `owner decision (D2)` or `agent default`. An untagged agent default goes to the open-questions list, not the body. Bad: "history is capped at 50 rows" when nobody gave 50.
- Reuse existing filters, creation flows and screens; showing a design is not new UI.
- Deliverables live in `$SD`; one status doc; no `-handoff-N` copies.
- `tdd.html`, the shareable TDD and the deck carry the current design only. A later round rewrites them ([Revision mode](#revision-mode)); it never appends an addendum.
- No deadline or estimate questions; size stages by dependency only.
- Don't design recovery for states the work itself makes impossible.

## Next steps

- `/autoplan` on the approved scope, for the product / architecture / design / devex / security lenses in parallel; fold its accepted fixes back with `/system-design --revise <packet-dir> --findings <file>`.
- `/system-design-video <packet dir>` for the whiteboard film of this packet: its boards are laid out from `diagrams/*.mmd`, its beats cite `packet.json` sections.
- `/specToProvenPR` to turn the approved TDD's PR order into proven PRs.
- `/design-verify` once a mockup has become a real screen.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/system-design-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. Under `AW_RESULT_SKILL`, write the same JSON to `AW_RESULT_FILE` too, with a question in `waiting`.

```aw-result
{
  "skill": "system-design",
  "slug": "loan-reminders",
  "packet_dir": "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders",
  "status_doc": "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/status.md",
  "artifacts": [
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/tdd.html",
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/tdd-share.html",
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/deck.html",
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/product-design.html",
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/packet.json",
    "/home/u/.agentic-workflow/acme-api/system-design/loan-reminders/status.md"
  ],
  "summary": "System design packet for loan-reminders written and verified."
}
```

Keys: `skill` (`system-design`), `artifacts` (absolute paths: the packet under `$AW_DIR/system-design/<slug>/` (TDD, `tdd-share.html`, `deck.html`, persona pages, `packet.json`, `status.md`)), `summary` (one line),
plus `slug` (design slug); `packet_dir` (absolute path of the packet directory); `status_doc` (absolute path of `$SD/status.md`).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
