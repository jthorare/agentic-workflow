# Status — `aw-skills-lean-core`

- **State:** Draft complete, ready for diagram rendering (`draw_diagrams.mjs`), PR card build (`build_prs.py`), share build (`build_share.py`), and packet manifest (`write_packet.py`).
- **Owner:** Joi
- **Scope:** 5 PRs across 3 milestones (`M1` reliability + missing native skills, `M2` Linear intake + delivery loop + `aw-meta`, `M3` lean 18-skill core + 6-Line Turn-0 Contract).

## Reconciled Issues
| Issue | Reconciliation | PR |
|---|---|---|
| `#4040` | Closed by shipping native `skills/simplify` (including `--prose` delegating to `scripts/check-prose.sh`). | PR 2 |
| `#5249` / `#5506` | Extended by `rootCause --linear <ID>` adding Jam transcript/console/network, Grafana/SigNoz logs, and read-only PlanetScale queries. | PR 3 |
| `#5267` | Aligned by `canary` + `landAndDeploy` adding Buildkite MCP precedence, Kubernetes pod restart deltas, and `--schedule +3h` soak checks. | PR 4 |
| `#3787` / `#5266` | Aligned by slimming `CORE_SKILLS` 37 -> 18 with opt-in packs and shipping the 6-Line Turn-0 Contract in `enhancePrompt` and `docs/conventions/prompting-playbook.md`. | PR 5 |

## Packet Files Authored
- `tdd.html` — Engineering TDD with ROI plan, lean core tier breakdown, delivery loop design, EARS requirements, `<!-- PR-CARDS -->` slot, closing sweeps, open questions, and locked decisions (`D1`–`D5`).
- `prs/pr-01.md` .. `prs/pr-05.md` — Five PR deep dives with verified `file:line` citations, risks, rollbacks, and test plans.
- `diagrams/{overview,skill-tiers,delivery-loop,pr-dag}.mmd` + `diagrams/colors.json` — Four focused diagrams (<= 10 nodes each).
- `share/story.json` — Single-source story for `tdd-share.html` and `deck.html` (`user_facing: false`, 4 visual slides).

## Decisions Recorded
- **D1:** `simplify --prose` delegates to `scripts/check-prose.sh` and closes `#4040`.
- **D2:** `rootCause --linear` permits strictly read-only PlanetScale queries (`planetscale_safe_read_query`).
- **D3:** Interactive `officeHours` / `withInterview` drop the `AskUserQuestion` ban while preserving Sindri headless `waiting`.
- **D4:** `canary` / `landAndDeploy` align with `#5267` without auto-rollback.
- **D5:** `CORE_SKILLS` slims from 37 default skills (36 + `bootstrap`) to 18 + `bootstrap` with non-destructive opt-in packs.
