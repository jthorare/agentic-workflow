---
name: design-verify
description: "Compare built web, iOS, or desktop screens against approved design mockups: capture screenshots, compute pixel diff %, and report region-level mismatches. Not for functional journeys or console errors (verify-app)."
argument-hint: "[--platform <web|ios|desktop>] [screen-name] [--route <path>]"
allowed-tools: Bash(git *), Bash(bash *), Bash(ls *), Bash(mkdir *), Bash(date *), Bash(cat *), Bash(cp *), Bash(ui-evidence *), Bash(command *), Bash(SHARED_DIR=*), Bash(source *), Read, Write, Glob, AskUserQuestion, mcp__plugin_playwright_playwright__browser_navigate, mcp__plugin_playwright_playwright__browser_resize, mcp__plugin_playwright_playwright__browser_wait_for, mcp__plugin_playwright_playwright__browser_snapshot, mcp__plugin_playwright_playwright__browser_console_messages, mcp__plugin_playwright_playwright__browser_take_screenshot, mcp__plugin_playwright_playwright__browser_evaluate, mcp__plugin_playwright_playwright__browser_close, mcp__xcodebuildmcp__session_show_defaults, mcp__xcodebuildmcp__discover_projs, mcp__xcodebuildmcp__list_schemes, mcp__xcodebuildmcp__list_sims, mcp__xcodebuildmcp__boot_sim, mcp__xcodebuildmcp__build_run_sim, mcp__xcodebuildmcp__build_sim, mcp__xcodebuildmcp__get_app_bundle_id, mcp__xcodebuildmcp__install_app_sim, mcp__xcodebuildmcp__launch_app_sim, mcp__xcodebuildmcp__snapshot_ui, mcp__xcodebuildmcp__screenshot, mcp__design-comparison__compare_design
---
<!-- MEMORY: SKIP -->

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

<!-- design-preamble -->
**Design context:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_design-preamble.md` and follow it before continuing.

---

# Design Verify — Unified Web, iOS & Desktop Mockup Diff

Captures screenshots of the built web, iOS, or desktop app, diffs them against approved mockup baselines, writes `$AW_DIR/design/verify/<run-id>/comparison-report.json` (`_shared/design-artifact-paths.md`), and reports region-level discrepancies.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused, or a question back to the user. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
ls "$SHARED_DIR/platform-detection.md" "$SHARED_DIR/design-artifact-paths.md"
```

If resolution or `ls` fails, stop and report (verdict `FAIL`) — do not guess the platform or schema.

## Step 1: Resolve Platform (Explicit Tie-Breaking)

Determine the target platform (`web`, `ios`, or `desktop`) in this exact order:

1. **`--platform <web|ios|desktop>` flag** — use it directly. Invalid values fail loudly.
2. **Explicit platform named in the request** (e.g. "the web page", "the iOS screen", "the Avalonia desktop app") — use it directly.
3. **Auto-detect** via `$SHARED_DIR/platform-detection.md`:
   - **Exactly 1 platform detected** — select it (`web`, `ios`, or `desktop`).
   - **0 platforms detected** — **never silently guess**. **Ask the user** once:
     `"No web, iOS, or desktop project files detected. Re-run with --platform <web|ios|desktop> or tell me which platform to verify."`
     If unanswered, stop and emit the Result block.
   - **2+ platforms detected** — **never silently guess**. **Ask the user** once:
     `"Multiple platforms detected (<list>). Which platform should I compare against mockups? Pass --platform <web|ios|desktop> or pick one."`
     If unanswered, stop and emit the Result block.

## Step 2: Load the Platform Sub-Guide & Execute

Read **only** the matching platform sub-guide from the toolkit — never load the other two:

- **web:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/design-verify/references/web.md`
- **ios:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/design-verify/references/ios.md`
- **desktop:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/design-verify/references/desktop.md`

Follow every step in that sub-guide (baselines check, lock acquire/release, `evidence-select.sh stamp`, capture/diff, writing `comparison-report.json`, region-level report honesty).

## Step 3: Print Normalized Verdict

Read `$RUN_DIR/comparison-report.json` (`overall.verdict` and `overall.max_diff_pct`) and print:

```text
design-verify: <PASS|WARN|FAIL> (max diff <N>%)
```

If no run directory or `comparison-report.json` was produced, report the failure and treat the run as `FAIL` for gating.

## Rules

- **Never silently guess a platform** on 0 or 2+ detected platforms — prompt once or require `--platform`.
- **Region-level findings only** unless backed by computed styles (web `browser_evaluate`).
- **Read-only verification** — never modify code, config, manifests, or mockups.
- **Always release the lock**, even on partial failure: `browser`, or the simulator with `sim-session.sh close`.

## Next steps

Gate suggestions on `overall.verdict` — suggest `/shipRelease` **only on PASS**:

- **PASS** — `/shipRelease`: diff is clean, ship the release
- **WARN** — `/design-refine`: address minor discrepancies, then `/design-verify --platform <platform>` again
- **FAIL** — `/design-refine` or `/design-implement`: significant deviation; do **not** ship until re-verified

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/design-verify-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`design-verify`), `artifacts` (absolute paths: `$AW_DIR/design/verify/<run-id>/comparison-report.json` and its diff images), `summary` (one line),
plus `run_id` (verify run id, `""` if none); `max_diff_pct` (`overall.max_diff_pct`, or `null` if none); `verdict` (`PASS | WARN | FAIL`); `platform` (`web | ios | desktop`, or `""` if unresolved).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
