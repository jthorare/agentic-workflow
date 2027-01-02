# Design Verify — iOS Sub-Guide (Simulator Screenshot Diff)

Loaded by `skills/design-verify/SKILL.md` only when the resolved platform is `ios`. Read `$SHARED_DIR/design-artifact-paths.md` and `$SHARED_DIR/sim-bootstrap.md`.

## Step 1: Load screens.json & Baselines

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
cat "$AW_DIR/design/screens.json" 2>/dev/null || echo "NO_SCREENS_JSON"
ls "$AW_DIR/design/"mockup-ios-*.png 2>/dev/null
ls "$AW_DIR/design/mockup-ios.png" 2>/dev/null || true
```

- **Screens:** `[screen-name]` if given, else every screen in `screens.json` with `"source": "design-mockup-ios"`.
- **Baselines:** `mockup-ios-<screen>.png` (light) and optional `mockup-ios-<screen>-dark.png` (dark). Bare `mockup-ios.png` is legacy (single light compare + warning).
- Missing entry/baseline → stop: `"No iOS mockup baseline for <screen>. Run /design-mockup-ios <screen> first."`
- Warn if `baseline_stale` is non-null.

## Step 2: Open the Simulator

Find the project, scheme and simulator per `$SHARED_DIR/sim-bootstrap.md` (`session_show_defaults` → `discover_projs`/`list_schemes` → `list_sims`), then open it:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" open "$PPID" "<simulator name or udid>"
```

On exit 75 another run has the simulator: report the line it prints and stop. Every failure branch after this step runs the `close` call of Step 5.

Launch with `build_run_sim` on the udid it printed.

## Step 3: Navigate via snapshot_ui

1. `mcp: xcodebuildmcp/snapshot_ui` — if target screen is already showing, continue.
2. Otherwise read `nav` recipe from `screens.json`. Probe UI-automation gesture tools first: if absent, print the exact capability message from `_shared/sim-bootstrap.md` and mark the screen `FAIL` (`navigation required but gestures unavailable`) rather than diffing the wrong screen.
3. Resolve label targets from `snapshot_ui`, execute each nav step, re-verify via `snapshot_ui`. Missing `nav` recipe → mark `FAIL`.

## Step 4: Create Run Directory & Stamp

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<screen-or-all>"
mkdir -p "$AW_DIR/design/verify/$RUN_ID"
echo "run-dir: $AW_DIR/design/verify/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…}: copy into comparison-report.json
```

Copy `pr`, `branch`, and `head` from `stamp` into `comparison-report.json` unchanged.

## Step 5: Capture Matrix, Diff & Write Report

Capture via `mcp: xcodebuildmcp/screenshot` into `$AW_DIR/design/verify/$RUN_ID/<screen>-<cell>.png`:
- `light` (diff vs `mockup-ios-<screen>.png`), `dark` (diff vs `mockup-ios-<screen>-dark.png` if present), `dynamic-type` (sanity check via `snapshot_ui`), `<class2>-light` (second device class when available).
- If appearance/Dynamic Type tools are disabled, mark those cells `SKIPPED — simulator management workflow not enabled` and cap `overall.verdict` at `WARN`.

Diff cells with baselines via `mcp: design-comparison/compare_design` (`≤2%` PASS · `2–10%` WARN · `>10%` FAIL). Write `comparison-report.json` (`viewport` holds the matrix cell). Region-level findings only — no Theme/token attribution on iOS.

Always close the simulator. This also gives the lock back:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" close "$PPID"
```
