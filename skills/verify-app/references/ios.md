# Verify App — iOS Sub-Guide (XcodeBuildMCP Simulator)

Loaded by `skills/verify-app/SKILL.md` only when the resolved platform is `ios`. Read `$SHARED_DIR/verification-lenses.md`, `$SHARED_DIR/evidence-pack.md`, and `$SHARED_DIR/sim-bootstrap.md` before planning. Ignore web-only flags (`--base-url`) with a one-line note.

## Journeys & Lenses

- **Journeys** (`_shared/verification-lenses.md`): ordered `{action, target, assertion}` steps with targets from `mcp: xcodebuildmcp/snapshot_ui`. Require ≥3 non-navigate interactive steps and ≥1 post-mutation assertion, or record `journey: waived — <reason>` (caps verdict at `WARN`).
- **iOS lenses:** `functional`, `visual`, `accessibility`, `error-state`, `appearance` (light + dark + one Dynamic Type step-up). Every lens lands in `pack.json.lenses[]`; skipped lenses carry `reason_if_skipped`.

## Step 1: Open the Simulator

Follow `_shared/sim-bootstrap.md`: `mcp: xcodebuildmcp/session_show_defaults` (if missing/wrong: `discover_projs` → `list_schemes`), pick the simulator, then open it **before** installing or launching any app:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" open "$PPID" "<simulator name or udid>"
```

On exit 75 another run has the simulator: report the line it prints and stop. Every failure branch after this step runs the `close` call of Step 5.

## Step 2: Launch the App & Probe Gestures

On the udid Step 1 printed: `mcp: xcodebuildmcp/build_run_sim` (or `build_sim` → `get_app_bundle_id` → `install_app_sim` → `launch_app_sim`). If build/launch fails, close the simulator and **Ask the user** instead of guessing a bundle ID.

**Gesture capability probe:** before any tap/swipe/type step, check whether UI-automation tools are enabled. If absent, print verbatim in reply text and repeat in the final reply:

"XcodeBuildMCP UI-automation workflow not enabled — see github.com/getsentry/XcodeBuildMCP/docs/CONFIGURATION.md. Interaction steps will be SKIPPED (verdict capped at WARN)."

Skip interaction steps, mark each `SKIPPED` with that reason, and cap the run verdict at `WARN`. Never call unprobed gesture tools.

## Step 3: Create Run Directory, Stamp & Build Plan

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<slug>"
mkdir -p "$AW_DIR/verification/$RUN_ID"
echo "run dir: $AW_DIR/verification/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…,"base":…}: copy into pack.json
```

Copy `pr`, `branch`, `head`, and `base` from `stamp` into `pack.json` unchanged.

**Plan source:** `--journey` file → explicit criteria → `auto` diff inference (`git diff --name-only HEAD~3..HEAD`, `git log --oneline -5`). Every check requires concrete pass criteria (expected element/label/state in hierarchy). Keep 3–8 checks. Confirm unless `--yes` or parent-invoked.

## Step 4: Execute Lenses

- **`functional` / `error-state`**: `snapshot_ui` → confirmed gesture tools → fresh `snapshot_ui` asserting expected vs actual element path.
- **`accessibility`**: `snapshot_ui` checking a11y labels/identifiers on every interactive element.
- **`visual`**: `mcp: xcodebuildmcp/screenshot` saved as `{run-id}/{check}-{variant}.png` (`light | dark | dynamic-type | <device>`). If `$AW_DIR/design/screens.json` has a baseline, call `mcp: design-comparison/compare_design` and record `pack.json.mockup_diff` (`≤2%` PASS, `2–10%` WARN, `>10%` FAIL; with `--baseline` and no baseline, FAIL). Region-level claims only.
- **`appearance`**: light + dark + one Dynamic Type step-up when simulator-management tools are enabled; otherwise `SKIPPED — simulator management workflow not enabled` (caps verdict at `WARN`).

## Step 5: Write Pack & Close the Simulator

Write `$AW_DIR/verification/$RUN_ID/pack.json` (`"schema": "evidence-pack/v1"`, `"skill": "verify-app"`, `"platform": "ios"`, `base_url: null`, `plan`, `pr`, `branch`, `head`, `base`, `lenses[]`, `journeys[]`, `cross_checks[]`, `artifacts[]`, `mockup_diff`, `started_at`, `finished_at`) and `report.md`.

**Verdict rollup:** any journey or lens `FAIL` ⇒ `FAIL`; waived journey or `SKIPPED` lens/interactions ⇒ at most `WARN`; else `PASS`.

Always close the simulator, success or failure. This also gives the lock back:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" close "$PPID"
```
