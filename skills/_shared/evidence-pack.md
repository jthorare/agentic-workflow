# Evidence Pack (shared)

Canonical verification-evidence layout (CD5) and `pack.json` schema. Producer: `verify-app` (`web`, `ios`, `desktop` sub-guides, every run). Consumers: `specToProvenPR`, `shipRelease`, `review`, `postReview`, `weeklyRetro`.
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

Without `pr`, a match on `branch` or on `head` is enough, with one exception: a pack whose `branch` is a default branch (`main`, `master`, or the branch `origin/HEAD` names) matches by `head` only. A verify run on `main` with no PR would otherwise prove a fork PR whose head branch is also `main`. A numeric `pr` in a `pack.json` counts as its integer (`12.0` is PR 12). In `evidence.md` front matter every value is text, so `pr: 12.0` matches nothing. A pack with none of the three fields belongs to no PR: that covers every pack written before the fields existed. `pick --record evidence.md --root "$AW_DIR/proof"` applies the same rule to the front matter of `proof/*/evidence.md`, newest file first: /postReview asks it that way.

A match by `pr` or `branch` does not look at `head`, so the pack picked can be older than the PR. When the pack has a `head` and the caller's head is another commit, `pick` still prints the folder and writes one line to stderr: `evidence-select: stale: <folder> was recorded at <head>, the caller asks at <head>`. `pick` only prints that line. A consumer that needs the pack's age compares the record's `head` with the PR head itself, as `skills/review/reviewer-prompt.md` does.

No output means no evidence. From a checkout (`--cwd`), `gh` down or logged out gives the same result for a pack that names its PR: the caller has no number to ask with. The consumer says so in plain words ("no verification pack for this PR") and goes on without an evidence section.

A producer gets the three fields from `bash "$SHARED_DIR/scripts/evidence-select.sh" stamp`, run in the checkout it verifies. It prints `{"pr":12,"branch":"feat/x","head":"<full sha>","base":"<full sha>"}`: `pr` is the branch's open PR or `null`, `branch` is `null` on a detached HEAD. `base` is the merge base with the PR's own base branch, the one `/review` checks the pack against. A branch stacked on another branch gets that branch's merge base, not the default branch's. With no open PR it falls back to `origin/HEAD`, then `main` or `master`. The producer copies all four into `pack.json` unchanged.

A run on a detached HEAD records `{"pr":null,"branch":null,"head":"<sha>"}`. That pack matches a PR only while the PR head is that exact commit: after one more commit `pick` prints nothing for it. Verify from the branch's checkout when the pack must outlive the next commit.

## Does the pack prove this head

`pick` finds the pack a PR owns; `check` says whether it proves the exact commit under review (issue 5222):

```bash
bash "$SHARED_DIR/scripts/evidence-select.sh" check --dir <folder pick printed> --head <head sha> --base <base sha> [--require-suite <name>]...
```

It prints `state=ok`, or `state=hold` with `reasons`: sorted, comma-joined codes, each named in the script's header.
Exit 0 ok, 1 hold, 2 usage. A pack holds when:

1. Its `head` is not the full head sha (`short-head`, `stale-head`, `no-head`), or with `--base` its `base` differs.
2. Its `verdict` is FAIL.
3. Its `preconditions` are missing or one fails. A service isn't `up`, or the role differs from `expected_role`. The
   actor names no seed, or the pack lists no fixtures. A fixture has no expectation, or it expects `">0"` rows and
   shows none.
   The scoped reviewer identity can't open the run.
4. An `artifacts` entry is not a non-empty file inside the folder.
5. A required suite has no `regression` row, a row that didn't PASS, a row with no `head`, or a row from another head.
6. It lists no evidence file: `artifacts` is empty and no cross-check has a `raw_output_file`.
7. A required kind (`--require-kind`) has no PASS row at this head through the shipped entry point.

The kinds are regression tests the application writes and the pack records (card 06 of issue 5222):

| Kind | The application's test |
|---|---|
| `persisted-save` | Two clients save through the production API in both orders, and the test reads the row back. An unrelated edit survives or shows a conflict |
| `partial-write` | The second of three writes fails, and recovery follows the approved rule |
| `flag-off` | The feature runs with its flag off |
| `compat-new-client-old-server` | The new client runs against the prior server |
| `compat-old-client-new-server` | The old client's requests replay against the new server |
| `cancel` | A request cancelled mid-flight leaves no partial state |
| `query-count` | The query count at 1 row equals the count at 100 rows: `counts: {"1": n, "100": n}` |
| `guard-removed` | A mutation run removes the new guard, and the test through the public entry point fails. PASS means it failed as it should |

A row's `entry` is `route` when the test goes through the shipped entry point (route, command or exported function).
A row with `entry: "helper"`, or no `entry`, holds as `kind-helper-only-<kind>`: it proves the helper, not the path.

A deliberate empty state passes: a fixture with `"expected": 0` and `"observed": 0`. A producer that can't fill
`preconditions` leaves it out, and the pack holds as `no-preconditions`. That's the honest answer: nobody checked.

`pick --root "$AW_DIR/design/verify"` does the same for design runs. There the record is `comparison-report.json`, with the same three fields (`design-artifact-paths.md`).

## pack.json schema

```json
{
  "schema": "evidence-pack/v1",
  "run_id": "20260727-153000-login-flow",
  "skill": "verify-app",
  "verdict": "PASS | WARN | FAIL",
  "platform": "web | ios | desktop",
  "pr": 12,
  "branch": "feat/login-flow",
  "head": "<full sha of the commit verified>",
  "base": "<full sha of the base the head was verified on>",
  "preconditions": {
    "services": [ { "name": "api", "status": "up | down" } ],
    "actor": { "role": "admin", "expected_role": "admin", "seed": "<seed or fixture-set id>" },
    "fixtures": [ { "name": "orders", "expected": "\">0\" or a whole number (0: a deliberate empty state)", "observed": 3 } ],
    "access": { "identity": "<the scoped reviewer identity that opened the run>", "status": "ok | denied" }
  },
  "regression": [ { "suite": "<commands.json id>", "kinds": [ "persisted-save" ], "entry": "route | helper",
                    "head": "<full sha it ran at>", "status": "PASS | FAIL", "counts": { "1": 4, "100": 4 } } ],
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

## The pack of a board's proof command

Sindri can run a command that proves a board card (`proof_evaluate`, `docs/workflows/blocks/proof_evaluate.md`). That command writes a pack with three more fields. Other packs leave them out.

```json
{
  "schema": "evidence-pack/v1", "verdict": "PASS",
  "card_id": "<$SINDRI_PROOF_CARD>", "head": "<$SINDRI_PROOF_HEAD>",
  "needs_subjective": false,
  "outcomes": [ { "headline": "Bundle is smaller", "metric": "Bundle", "before": "65.8", "after": "9.4", "delta": "-86%",
                  "unit": "KB", "kind": "objective | subjective", "shape": "metricDelta | invariant", "improved": true,
                  "evidenceRef": "pack.json" } ]
}
```

- Write it to `$SINDRI_PROOF_DIR/pack.json`, at most 512 KiB, with `before.png` and `after.png` beside it when there are pictures.
- At least one outcome is `objective`, and there are at most 8. All values are text. Measure `before` and `after`; never estimate them.
- Set `needs_subjective` to `true` when a person must look at the result. Sindri then asks the owner.
- A proof of screens adds `visuals`: one entry per screen with `baselineKey`, `diffScore` (0 to 1, or null without an accepted picture), `pageLintCount` and `judgeVerdict`.
  Put `visual-<baselineKey>-before.png` and `visual-<baselineKey>-after.png` beside the pack. `ui-evidence run --sindri-pack` writes all of it.
- Exit with 0 only when the proof passed, and with 2 only when the change failed it. Any other code says that the command broke. Sindri reads the pack only after 0.

## Producer/consumer contract

| Role | Skill | Obligation |
|---|---|---|
| Producer | verify-app (`references/web.md`) | writes `pack.json` + `report.md` on every run, with `pr`, `branch`, `head`, and `base` from `stamp` |
| Producer | verify-app (`references/ios.md`) | writes `pack.json` + `report.md` on every run, with `pr`, `branch`, `head`, and `base` from `stamp` |
| Producer | verify-app (`references/desktop.md`) | writes `pack.json` + `report.md` on every run, with `pr`, `branch`, `head`, and `base` from `stamp` and the desktop run's `summary.json` and images beside them |
| Consumer | specToProvenPR | stage proof links the pack's run-id dir (CD6) |
| Consumer | shipRelease | embeds the branch's pack (`pick --cwd .`) in the PR `## Evidence` section |
| Consumer | review | injects the PR's pack (`pick`) as reviewer `{evidence}` |
| Consumer | postReview | reads no pack: it puts the PR's `proof/*/evidence.md` (`pick --record evidence.md`) under `### Evidence` |
| Consumer | weeklyRetro | trend analysis over pack verdicts |

**Gate rule:** a FAIL verdict, or a missing pack on a user-facing diff, blocks PR-open / mark-ready.
