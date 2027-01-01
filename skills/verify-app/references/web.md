# Verify App — Web Sub-Guide (Playwright)

Loaded by `skills/verify-app/SKILL.md` only when the resolved platform is `web`. Read `$SHARED_DIR/verification-lenses.md` and `$SHARED_DIR/evidence-pack.md` before planning.

## Verifier Subagent

Browser driving stays out of the caller's context (`_shared/thin-orchestrator.md`, item 1). **Spawn a subagent** (tier: default), the verifier, for the steps below. Give it the parsed arguments, the run directory, and this file's path. It takes snapshots and screenshots, writes the pack, releases the browser lock, and answers with:

```text
verdict: PASS | WARN | FAIL
artifact: <absolute path to verification/<run-id>/pack.json>
failed: <lens or journey step>: <1-line cause>   (one line per failed check, none when all passed)
```

When already running inside a verifier subagent spawned by a parent, run the steps directly with no nested spawn.

## Journeys & Lenses

- **Journeys** (`_shared/verification-lenses.md`): ordered `{action, target, assertion}` steps (`action ∈ navigate | click | fill | select | press | wait`). Require ≥3 non-navigate interactive steps and ≥1 assertion after a state-mutating action; otherwise rework or record `journey: waived — <reason>` (caps verdict at `WARN`).
- **Web lenses:** `functional`, `visual`, `accessibility`, `error-state`, `responsive`. All run by default; `--lenses` narrows. Every lens lands in `pack.json.lenses[]`; skipped lenses carry `reason_if_skipped`.

## Step 1: Detect the App URL

Use `--base-url` if provided. Otherwise check `package.json` (`scripts.dev`/`scripts.start`: Next.js `:3000`, Vite `:5173`, Angular `:4200`, generic `:3000`) and `AGENTS.md`. Probe reachability with a read-only HTTP request (or wait until Step 2 holds the browser lock before calling `mcp: playwright/browser_navigate`); if unreachable, close any opened browser, release the lock if acquired, and report `FAIL`.

## Step 2: Acquire Browser Lock

Acquire the browser lock **before** driving Playwright (`browser_navigate`, clicks, or snapshots). Single Bash invocation (shell state does not persist between calls; `skill-lock.sh` enables `set -euo pipefail`):

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
LOCK_NAME=browser source "$SHARED_DIR/skill-lock.sh"; acquire_lock
```

On timeout: `"Another browser verification session is in progress. Wait for it to finish or remove ~/.agentic-workflow/.browser.lock if stale."` Every failure branch after acquisition must close the browser, re-source, and call `release_lock` (use `return`, not `exit`, in sourced context).

## Step 3: Create Run Directory, Stamp & Preconditions

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RUN_ID="$(date -u +%Y%m%d-%H%M%S)-<slug>"
mkdir -p "$AW_DIR/verification/$RUN_ID"
echo "run dir: $AW_DIR/verification/$RUN_ID"
bash "$SHARED_DIR/scripts/evidence-select.sh" stamp   # {"pr":…,"branch":…,"head":…,"base":…}: copy into pack.json
```

Copy `pr`, `branch`, `head`, and `base` from `stamp` into `pack.json` unchanged (`null` included). Never compute `base` separately — always take `base` from `stamp`.

Record **preconditions** in `pack.json.preconditions` (`_shared/evidence-pack.md`, "Does the pack prove this head"):
1. `services`: probe each service's health URL with `curl -fsS` (`up` or `down`; any `down` stops with a `FAIL` pack).
2. `actor`: signed-in `role`, `expected_role`, and loaded `seed`/fixture set.
3. `fixtures`: for each record type read, `expected` (`">0"` or `0` for deliberate empty state) and `observed`.
4. `access`: scoped reviewer identity (`ok` or `denied`).
5. `base`: copied verbatim from `stamp`.

Also record any repo regression suites (`commands.json` entries with `regression` in `terms`) run at this head in `pack.json.regression` (`suite`, `kinds`, `entry: "route" | "helper"`, `head`, `status`, and `counts: {"1": n, "100": n}` for `query-count`).

**Plan source (first match wins):** `--journey` file → explicit criteria → `auto` diff inference (`git diff --name-only HEAD~3..HEAD` and `git log --oneline -5`). Keep 3–8 checks (split beyond 10). Confirm plan unless `--yes` or parent-invoked.

## Step 4: Execute Lenses

- **`functional`**: run each interactive step (`browser_click`, `browser_fill_form`, `browser_press_key`, `browser_select_option`, `browser_navigate`, `browser_wait_for`) as its own tool call, asserting with `browser_snapshot` after each. Then check `browser_console_messages` (no uncaught errors) and `browser_network_requests` (no failed calls).
- **`visual`**: `browser_take_screenshot` saved as `{run-id}/{check}-{viewport}.png`. Check `$AW_DIR/design/screens.json`; if a baseline covers the screen/viewport, call `mcp: design-comparison/compare_design` and record `pack.json.mockup_diff` (CD11: `≤2%` PASS, `2–10%` WARN, `>10%` FAIL). With `--baseline` and no covering baseline, FAIL. Claim region-level deviations only unless backed by `browser_evaluate` computed styles.
- **`accessibility`**: inspect `browser_snapshot` tree — labels, roles, heading order, keyboard reachability. Any interactive `button`, `link`, or `textbox` with no quoted accessible name is a FAIL naming its ref and role.
- **`error-state`**: submit invalid input / unknown routes; assert visible error UI and no uncaught console exception.
- **`responsive`**: `browser_resize` across mobile (`375×812`), tablet (`768×1024`), desktop (`1440×900`); re-snapshot (and re-screenshot if `visual` active).

Close the browser with `mcp: playwright/browser_close`.

## Step 5: Write Pack & Release Browser Lock

Write `$AW_DIR/verification/$RUN_ID/pack.json` (`"schema": "evidence-pack/v1"`, `"skill": "verify-app"`, `"platform": "web"`, `base_url`, `plan`, `pr`, `branch`, `head`, `base`, `preconditions`, `regression`, `lenses[]`, `journeys[]`, `cross_checks[]`, `artifacts[]`, `mockup_diff`, `started_at`, `finished_at`) and `report.md`.

**Verdict rollup:** any journey or lens `FAIL` ⇒ `FAIL`; waived journey, `SKIPPED` lens, or mockup diff `2–10%` ⇒ at most `WARN`; else `PASS`.

Always release the browser lock, success or failure:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
LOCK_NAME=browser source "$SHARED_DIR/skill-lock.sh"; release_lock
```
