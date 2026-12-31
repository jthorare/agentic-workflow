# Design Verify — Web Sub-Guide (Playwright Screenshot Diff)

Loaded by `skills/design-verify/SKILL.md` only when the resolved platform is `web`. Read `$SHARED_DIR/design-artifact-paths.md` for `screens.json` (CD4), baseline naming (CD3), and `comparison-report.json`.

## Step 1: Load screens.json & Baselines

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
cat "$AW_DIR/design/screens.json" 2>/dev/null || echo "NO_SCREENS_JSON"
ls "$AW_DIR/design/"mockup-web-*.png 2>/dev/null
ls "$AW_DIR/design/"mockup-*.png 2>/dev/null | grep -v -e 'mockup-web-' -e 'mockup-ios' || true
```

- **Screens:** `[screen-name]` if given, else every screen in `screens.json` with `"source": "design-mockup-web"`.
- **Baselines:** `mockup-web-<screen>-<viewport>.png` per screen's `baselines` map; viewports from `screens.json` (`mobile` 375×812, `tablet` 768×1024, `desktop` 1440×900). Bare `mockup-<screen>.png` is legacy (single desktop compare + warning).
- Missing entry/baseline → stop: `"No mockup baseline for <screen>. Run /design-mockup-web <screen> first."`
- Warn (do not stop) if `baseline_stale` is non-null or `mockup-<screen>.html` is newer than baseline PNGs.

## Step 2: Resolve Route per Screen (Fail Loudly)

Order: `--route <path>` (single screen only) → `screens.json` `.screens.<screen>.route`. Never default to `/` — if unknown, mark screen `FAIL` (`reason: route unknown`). Detect base URL from `package.json` (typically `http://localhost:3000`); if unreachable, release lock and stop.

## Step 3: Create Run Directory & Stamp

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<screen-or-all>"
mkdir -p "$AW_DIR/design/verify/$RUN_ID"
echo "run-dir: $AW_DIR/design/verify/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…}: copy into comparison-report.json
```

Copy `pr`, `branch`, and `head` from `stamp` into `comparison-report.json` unchanged.

## Step 4: Acquire Browser Lock

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
LOCK_NAME=browser source "$SHARED_DIR/skill-lock.sh"; acquire_lock
```

Every failure branch after acquisition must re-source and call `release_lock` (`return`, not `exit`).

## Step 5: Capture & Diff (Inline, per Screen × Viewport)

For each screen × viewport:
1. `mcp: playwright/browser_navigate` → `browser_resize` → `browser_wait_for`.
2. `mcp: playwright/browser_snapshot` — confirm expected screen rendered (redirect/404/auth wall → FAIL, do not diff wrong page).
3. `mcp: playwright/browser_console_messages` — record errors.
4. `mcp: playwright/browser_take_screenshot` → `$AW_DIR/design/verify/$RUN_ID/<screen>-<viewport>.png`.
5. `mcp: design-comparison/compare_design` — reference baseline vs capture; record numeric `diff_pct` and save diff image to `<screen>-<viewport>-diff.png`.
6. *(Optional)* `mcp: playwright/browser_evaluate` `getComputedStyle` only when attributing a deviation to a specific token.
7. `mcp: playwright/browser_close` once after the last cell.

Per-cell verdict (CD11): `≤2%` PASS · `2–10%` WARN · `>10%` FAIL.

## Step 6: Write comparison-report.json, Report & Release Lock

Write `$AW_DIR/design/verify/$RUN_ID/comparison-report.json` (`schema: "comparison-report/v1"`, `run_id`, `pr`, `branch`, `head`, `screens[]`, `overall: { max_diff_pct, verdict }`). Report deviating regions only (no token attribution without `browser_evaluate`). Print the table and artifacts path.

Always release the browser lock:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
LOCK_NAME=browser source "$SHARED_DIR/skill-lock.sh"; release_lock
```
