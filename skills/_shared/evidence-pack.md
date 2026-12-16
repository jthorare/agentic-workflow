# Evidence Pack (shared)

Canonical verification-evidence layout (CD5) and `pack.json` schema. Producers: verify-web, verify-ios, verify-desktop (every run). Consumers: verify-app, specToProvenPR, shipRelease, review, postReview, weeklyRetro.
Referenced via: SHARED_DIR pattern (CD2).

## Layout (CD5)

Dir: `$AW_DIR/verification/<run-id>/` where `run-id = $(date -u +%Y%m%d-%H%M%S)-<slug>`.

Contains:
- `pack.json` — machine-readable result (schema below)
- `report.md` — human-readable summary
- screenshots named `<check>-<viewport>.png`
- raw cross-check output files

## The pack of a PR

`$AW_DIR/verification/` holds the packs of every branch of the repo. The newest folder can prove another PR (issue 5000), so a consumer never takes it. It asks the selector:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
bash "$SHARED_DIR/scripts/evidence-select.sh" pick --root "$AW_DIR/verification" --pr <number> --branch <head branch> --head <head sha>
bash "$SHARED_DIR/scripts/evidence-select.sh" pick --root "$AW_DIR/verification" --cwd .   # from the PR's own checkout
```

`pick` prints the newest run folder whose `pack.json` belongs to the PR, or nothing. A pack belongs to a PR by three top-level fields:

| Field | Rule |
|---|---|
| `pr` | A number, `#number` or a PR link. When present and not `null` it decides alone: it must name this PR |
| `branch` | Equals the PR's head branch |
| `head` | 7 or more hex characters that start the PR's head sha |

Without `pr`, a match on `branch` or on `head` is enough. A pack with none of the three fields belongs to no PR: that covers every pack written before the fields existed. `pick --record evidence.md --root "$AW_DIR/proof"` applies the same rule to the front matter of `proof/*/evidence.md`, newest file first: /postReview asks it that way.

No output means no evidence. The consumer says so in plain words ("no verification pack for this PR") and goes on without an evidence section.

A producer gets the three fields from `bash "$SHARED_DIR/scripts/evidence-select.sh" stamp`, run in the checkout it verifies. It prints `{"pr":12,"branch":"feat/x","head":"<full sha>"}`: `pr` is the branch's open PR or `null`, `branch` is `null` on a detached HEAD. The producer copies the three into `pack.json` unchanged.

`pick --root "$AW_DIR/design/verify"` does the same for design runs. There the record is `comparison-report.json`, with the same three fields (`design-artifact-paths.md`).

## pack.json schema

```json
{
  "schema": "evidence-pack/v1",
  "run_id": "20260727-153000-login-flow",
  "skill": "verify-web",
  "verdict": "PASS | WARN | FAIL",
  "platform": "web | ios | desktop",
  "pr": 12,
  "branch": "feat/login-flow",
  "head": "<full sha of the commit verified>",
  "base_url": "http://localhost:3000",
  "plan": "<path to verification-plan.md or null>",
  "lenses": [ { "name": "functional", "status": "PASS|WARN|FAIL|SKIPPED",
                "reason_if_skipped": null,
                "checks": [ { "id": 1, "desc": "...", "status": "PASS|FAIL", "evidence": "<text or artifact filename>" } ] } ],
  "journeys": [ { "name": "...", "status": "PASS|FAIL",
                  "steps": [ { "action": "click", "target": "...", "assertion": "...", "status": "PASS|FAIL" } ] } ],
  "cross_checks": [ { "claim": "...", "command": "...", "raw_output_file": "...", "status": "PASS|FAIL" } ],
  "artifacts": [ "01-login-mobile.png" ],
  "mockup_diff": { "screen": "...", "viewport": "...", "pct": 3.2, "verdict": "WARN" },
  "started_at": "...", "finished_at": "..."
}
```

## Producer/consumer contract

| Role | Skill | Obligation |
|---|---|---|
| Producer | verify-web | writes `pack.json` + `report.md` on every run, with `pr`, `branch` and `head` from `stamp` |
| Producer | verify-ios | writes `pack.json` + `report.md` on every run, with `pr`, `branch` and `head` from `stamp` |
| Producer | verify-desktop | writes `pack.json` + `report.md` on every run, with `pr`, `branch` and `head` from `stamp` and the desktop run's `summary.json` and images beside them |
| Consumer | verify-app | returns `{verdict, evidence_path}` from the sub-skill's pack |
| Consumer | specToProvenPR | stage proof links the pack's run-id dir (CD6) |
| Consumer | shipRelease | embeds the branch's pack (`pick --cwd .`) in the PR `## Evidence` section |
| Consumer | review / postReview | inject the PR's pack (`pick`) as reviewer `{evidence}` |
| Consumer | weeklyRetro | trend analysis over pack verdicts |

**Gate rule:** a FAIL verdict, or a missing pack on a user-facing diff, blocks PR-open / mark-ready.
