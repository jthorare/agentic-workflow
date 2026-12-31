# Design Verify — Desktop Sub-Guide (Real-App Screen Diff)

Loaded by `skills/design-verify/SKILL.md` only when the resolved platform is `desktop`. Read `$SHARED_DIR/desktop-evidence.md` and `$SHARED_DIR/design-artifact-paths.md`.

## Step 1: Load Config & Pick Screens

Follow "Config (read first)" in `$SHARED_DIR/desktop-evidence.md` (`<repo>/.agentic-workflow/evidence.json` + screens manifest).
- **Screens:** `[screen-name]` if given, else every manifest screen touched by the diff, else all.
- A requested screen missing from the manifest or lacking a mockup stops the run (`FAIL`).

## Step 2: Create Run Directory & Stamp

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<screen-or-all>"
mkdir -p "$AW_DIR/design/verify/$RUN_ID"
echo "run-dir: $AW_DIR/design/verify/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…}: copy into comparison-report.json
```

Copy `pr`, `branch`, and `head` from `stamp` into `comparison-report.json` unchanged.

## Step 3: Run, Judge & Write comparison-report.json

Execute "Running it" in `$SHARED_DIR/desktop-evidence.md` (workflow engine when present, else `ui-evidence desktop-run`) into `$AW_DIR/design/verify/$RUN_ID`, then judge per "Judging it" (open every `side-by-side.png` and `diff.png`).

Write `$AW_DIR/design/verify/$RUN_ID/comparison-report.json` (`schema: "comparison-report/v1"`, `pr`, `branch`, `head`, `screens[]` with `viewport: "<WxH>"`, `overall: { max_diff_pct, verdict }`). Desktop screens are strictly `PASS` or `FAIL` (never `WARN`); errored/refused screens record `diff_pct: 100`, `verdict: "FAIL"`. Report region-level mismatches and point at `side-by-side.png`.
