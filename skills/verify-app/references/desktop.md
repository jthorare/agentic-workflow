# Verify App — Desktop Sub-Guide (Real App on Seeded Data)

Loaded by `skills/verify-app/SKILL.md` only when the resolved platform is `desktop`. Read `$SHARED_DIR/desktop-evidence.md`, `$SHARED_DIR/evidence-pack.md`, and `$SHARED_DIR/verification-lenses.md` before planning. Ignore web-only flags (`--base-url`) with a one-line note.

## Verifier Subagent

The app run and image review stay out of the caller's context (`_shared/thin-orchestrator.md`, item 1). **Spawn a subagent** (tier: default), the verifier, for the steps below. Give it the parsed arguments and this file's path. It opens the screen images, writes the pack, and answers with:

```text
verdict: PASS | WARN | FAIL
artifact: <absolute path to verification/<run-id>/pack.json>
failed: <screen>: <1-line cause>   (one line per failed or mismatched screen, none when all passed)
```

When already running inside a verifier subagent spawned by a parent, run directly with no nested spawn.

## Arguments

- **`--screens <csv>`**: manifest screen names; default inferred from diff.
- **`--journey <path>`**: map journeys onto manifest screens; any screen the manifest lacks is reported as **not covered** (`WARN`, naming the screen) — never improvised.
- **`--lenses`, `--visual`, `--baseline`**: desktop always runs visual mockup diffing (satisfying `--baseline`); other lenses are `SKIPPED — desktop evidence checks layout against mockups only` unless covered by manifest screens.

## Step 1: Resolve Config & Screens

Follow "Config (read first)" in `$SHARED_DIR/desktop-evidence.md`. Missing `evidence.json`, `desktop` section, manifest, or requested screen stops with `FAIL`.

Pick screens via `--screens` or diff inference (`git diff --name-only HEAD~3..HEAD`, `git log --oneline -5`). Map changed `*.axaml`, code-behind, view-models, styles, and resources to manifest screens; when ambiguous, include the screen.

## Step 2: Create Run Directory, Stamp & Run

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<slug>"
mkdir -p "$AW_DIR/verification/$RUN_ID"
echo "run dir: $AW_DIR/verification/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…,"base":…}: copy into pack.json
```

Copy `pr`, `branch`, `head`, and `base` from `stamp` into `pack.json` unchanged.

Execute "Running it" in `$SHARED_DIR/desktop-evidence.md` into `$AW_DIR/verification/$RUN_ID` (workflow engine when registered, else `ui-evidence desktop-run`). Copy engine summary and images into the run directory so the pack is self-contained. Do not retry a failed run to get a pass; `broken` runs are repaired at most twice by the recipe or reported.

## Step 3: Judge & Write the Evidence Pack

Judge per "Judging it" in `$SHARED_DIR/desktop-evidence.md`: open every screen's `side-by-side.png` (and `diff.png` when `diffPercent > 0`). Any screen with `passed: false`, a `problem`, or an unaccepted mismatch is `FAIL` (region-level findings only).

Write `pack.json` (`"schema": "evidence-pack/v1"`, `"skill": "verify-app"`, `"platform": "desktop"`, `pr`, `branch`, `head`, `base`, `lenses[]`, `mockup_diff`, `artifacts[]`, `cross_checks[]`) and `report.md` into `$AW_DIR/verification/$RUN_ID`:

- `verdict`: `FAIL` if any screen failed, mismatched, or the run was refused/errored; `WARN` if a `--journey` screen was uncovered or a requested lens skipped while all run screens passed; else `PASS`.
- Print the screen table (`screen | size | diff % | verdict | mismatches`) and artifacts path.
