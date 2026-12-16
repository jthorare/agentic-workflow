# Plan Directory Layout (shared)

Canonical `plans/<date>-<slug>/` manifest and reader matrix for officeHours, autoplan, the 5 plan lenses, withInterview, and specToProvenPR.
Referenced via: SHARED_DIR pattern (CD2).

## Manifest (officeHours names win)

`$AW_DIR/plans/<date>-<slug>/` contains:

| File | Purpose |
|---|---|
| `plan.md` | Top-level plan / consolidated spec |
| `product.md` | Product requirements (EARS) |
| `engineering.md` | Engineering design |
| `design-brief.md` | Design brief |
| `TASKS.md` | Task breakdown |
| `interview.md` | withInterview transcript (if run) |
| `stages.md` | specToProvenPR stage state |
| `product-review.md` · `arch-review.md` · `design-review.md` · `devex-review.md` · `security-review.md` | Lens review outputs of a lens run on its own |
| `consolidated-review.md` | autoplan rollup: a copy of the latest round's review |
| `ledger.json` | autoplan finding ledger: stable ids and status per finding, verdict per round |
| `rounds/r<N>/` | autoplan round N: plan snapshot, `plan.diff`, the lens reviews and `consolidated-review.md` (`skills/autoplan/SKILL.md`) |

## Reader matrix

| Lens | Reads |
|---|---|
| productReview | plan.md + product.md + engineering.md |
| archReview | plan.md + engineering.md + TASKS.md |
| planDesignReview | plan.md + design-brief.md + product.md |
| planDevexReview | plan.md + engineering.md + TASKS.md |
| cso (plan mode) | plan.md + engineering.md + product.md |

## System-design packet

A `/system-design` packet folder holds `packet.json`. A lens given a packet folder reads these files, never a `plan.md`:

| File | Holds |
|---|---|
| `doc.md` | the design doc, generated from `packet.json`: sections, phases, EARS criteria, test rows |
| `tdd.html` | the engineering page |
| `prs/pr-NN.md` | one card per PR: summary, code changes as `path:line`, tests |
| `product-design.html` | the product and design page |
| `status.md` | decisions, scope and open questions |

Every lens reads all five, weighted per the reader matrix: `tdd.html` and `prs/` stand in for `engineering.md` and `TASKS.md`, `product-design.html` for `product.md` and `design-brief.md`. `/autoplan` writes a packet's rounds to `<packet>/reviews/r<N>/`. Changes go back through `/system-design`'s Revision mode, never by hand: `write_packet.py` writes `packet.json` and `doc.md`.

## Legacy aliases

`requirements.md` → `product.md`; `design.md` → `engineering.md`. Fall back to the legacy name only if the canonical file is absent.
