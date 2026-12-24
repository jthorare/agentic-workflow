# Status — `sindri-orchestration-templates`

- **Title:** Sindri End-to-End Orchestration Primitives & 6 Stock Workflow Templates
- **State:** Draft authored; diagram node caps, story schema, and TDD legibility verified
- **Reconciles:** `#5263`, `#5265`, `#5267`, `#5222` (Ph16–17), `#3787`, `#5398`, `#5411`, `#5266`, `#5249`/`#5506`

## Deliverables Written
- `tdd.html` — Engineering TDD with `#roi` first, 4 diagram figures, EARS requirements, `<!-- PR-CARDS -->`, `<details class="deep-ref">` C# + SQLite `0026` + `GraphSpec` v1 JSON blocks, open questions, and locked decisions.
- `prs/pr-01.md` .. `prs/pr-05.md` — Five reviewable PR cards with real `file:line` citations against `src/Sindri/` and `tests/Aw.Sindri.Tests/`.
- `diagrams/{overview,gate-state,template-catalog,pr-dag}.mmd` + `diagrams/colors.json` — Four focused Mermaid specs (all <= 12 nodes) with Sindri role color rules.
- `share/story.json` — Single-source story (`user_facing: false`, 5 visual slides across 2 chapters) ready for `build_share.py`.

## Open Decisions
1. High-risk `apr_<ulid>` approval token default TTL: 1h (recommended) vs 15m.
2. `campaign-coordinator-v1` WIP cap scope: global 5-agent + per-repo 7-PR (recommended) vs strictly per-repo.
3. `post-deploy-verify-v1` soak intervals: default `+10m`/`+3h` with node-config overrides (recommended) vs fixed.

## Next Steps (Parent Pipeline)
1. Render `diagrams/*.svg` via `draw_diagrams.mjs` against running tldraw instance.
2. Run `build_prs.py` on `tdd.html` + `prs/`.
3. Run `build_share.py` to generate `tdd-share.html` and `deck.html`.
4. Run `write_packet.py` to generate `packet.json` and `doc.md`, then `verify_page.mjs`.
