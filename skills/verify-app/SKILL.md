---
name: verify-app
description: "Verify a running web, iOS, or desktop app before shipping: run interactive journeys, check errors and accessibility, and write an evidence pack. Not for mockup pixel-diffing (design-verify) or PR screenshot tables (ui-evidence)."
argument-hint: "[--platform <web|ios|desktop>] [--journey <path>] [--lenses <csv>] [--visual] [--baseline] [--yes] [--base-url <url>] [--screens <csv>] [--no-ui-evidence] [criteria or 'auto']"
allowed-tools: Bash(git *), Bash(bash *), Bash(ls *), Bash(mkdir *), Bash(date *), Bash(cat *), Bash(cp *), Bash(ui-evidence *), Bash(command *), Bash(SHARED_DIR=*), Bash(source *), Agent, Read, Write, Glob, Grep, AskUserQuestion, Skill, mcp__plugin_playwright_playwright__browser_navigate, mcp__plugin_playwright_playwright__browser_snapshot, mcp__plugin_playwright_playwright__browser_take_screenshot, mcp__plugin_playwright_playwright__browser_click, mcp__plugin_playwright_playwright__browser_fill_form, mcp__plugin_playwright_playwright__browser_press_key, mcp__plugin_playwright_playwright__browser_resize, mcp__plugin_playwright_playwright__browser_console_messages, mcp__plugin_playwright_playwright__browser_network_requests, mcp__plugin_playwright_playwright__browser_wait_for, mcp__plugin_playwright_playwright__browser_evaluate, mcp__plugin_playwright_playwright__browser_select_option, mcp__plugin_playwright_playwright__browser_close, mcp__xcodebuildmcp__session_show_defaults, mcp__xcodebuildmcp__list_sims, mcp__xcodebuildmcp__boot_sim, mcp__xcodebuildmcp__open_sim, mcp__xcodebuildmcp__build_sim, mcp__xcodebuildmcp__build_run_sim, mcp__xcodebuildmcp__get_app_bundle_id, mcp__xcodebuildmcp__install_app_sim, mcp__xcodebuildmcp__launch_app_sim, mcp__xcodebuildmcp__screenshot, mcp__xcodebuildmcp__snapshot_ui, mcp__xcodebuildmcp__list_schemes, mcp__xcodebuildmcp__discover_projs, mcp__design-comparison__compare_design
---
<!-- MEMORY: SKIP -->

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

---

# Verify App — Unified Web, iOS & Desktop Verification

Verifies a running web, iOS, or desktop app through interactive journeys and verification lenses, writing an evidence pack (`pack.json` + `report.md`) per `_shared/evidence-pack.md`.

Every run ends with the [Done checklist](#done-checklist), whatever the outcome: PASS, WARN, FAIL, SKIPPED, stopped, or a question back to the user. Run the [Result block](#result-block)'s gate now, in the same Bash call as the shared references and ahead of their `ls`, so you know `AW_RESULT` even if `ls` fails. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"
echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
ls "$SHARED_DIR/platform-detection.md" "$SHARED_DIR/evidence-pack.md" "$SHARED_DIR/verification-lenses.md"
```

If resolution or `ls` fails, stop and report through the [Done checklist](#done-checklist) (verdict FAIL) — never guess the platform or improvise lens rules.

## Under Sindri (`AW_RESULT_SKILL=verify-app`)

Use `target` as the criteria and `url` as the optional web base URL. Never push.
Report the absolute `report.md` path in `report`. Use `""` if no report exists.
A skipped check retains `SKIPPED` and its reason. Sindri maps it to `warn`, never to `pass`.
When platform detection needs a choice, return `waiting` before launching anything.

For any question, use the [Result block](#result-block) `waiting` field and stop. Skip interactive prompts.

## Step 1: Parse Arguments & UI-Surface Gate

| Argument | Meaning |
|----------|---------|
| `--platform <web\|ios\|desktop>` | Target platform explicitly (bypasses project-file detection and resolves ties) |
| `--journey <path>` | Path to a `verification-plan.md` (template: `_shared/verification-plan-template.md`); stop with FAIL if missing |
| `--lenses <csv>` | Narrow the lens set (catalog: `_shared/verification-lenses.md`) |
| `--visual` | Include the `visual` lens |
| `--baseline` | Require visual diffing against `screens.json` baselines — FAIL if none exist |
| `--yes` | Non-interactive: auto-approve the plan (set automatically when parent-invoked) |
| `--base-url <url>` | Override app-URL detection (web only; ignored with a note on iOS/desktop) |
| `--screens <csv>` | Desktop only: manifest screen names to verify (ignored with a note on web/iOS) |
| `--no-ui-evidence` | Owner opt-out: skip immediately with verdict `SKIPPED` |
| `auto` / criteria | Diff-inference mode / explicit verification criteria |

If `--journey` is given and the path does not exist, **stop** and report through the [Done checklist](#done-checklist) (verdict FAIL).

**UI-surface gate:** in auto mode (`auto` or no arguments, with no `--journey`, `--screens`, or explicit criteria) and whenever `--no-ui-evidence` is given, run:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/ui-surface.sh" --base HEAD~3 [--no-ui-evidence]
```

Exit 1 ends the run with no browser/app launch and no pack: verdict `SKIPPED`, line 1 as `skip_reason`, no question. `SKIPPED` is not `FAIL`. Exit 2 (or any other non-zero exit) fails the gate loudly — never turn a `git diff` error into `SKIPPED`.

## Step 2: Resolve Platform (Explicit Tie-Breaking)

Determine the target platform (`web`, `ios`, or `desktop`) in this exact order:

1. **`--platform <web|ios|desktop>` flag** — use it directly. Invalid values fail loudly.
2. **Explicit platform named in the request** (e.g. "the web app", "the iOS app", "the desktop app") — use it directly, even when detection finds none or multiple.
3. **Auto-detect** via `$SHARED_DIR/platform-detection.md`:
   - **Exactly 1 platform detected** — select it (`web`, `ios`, or `desktop`).
   - **0 platforms detected** — **never silently guess**. **Ask the user** once:
     `"No web, iOS, or desktop project files detected. Re-run with --platform <web|ios|desktop> or tell me which platform to verify."`
     If unanswered, stop through the [Done checklist](#done-checklist).
   - **2+ platforms detected** — **never silently guess**. **Ask the user** once:
     `"Multiple platforms detected (<list>). Which platform should I verify? Pass --platform <web|ios|desktop> or pick one."`
     If unanswered, stop through the [Done checklist](#done-checklist).

## Step 3: Load the Platform Sub-Guide & Execute

Read **only** the matching platform sub-guide from the toolkit — never load the other two:

- **web:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/verify-app/references/web.md`
- **ios:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/verify-app/references/ios.md`
- **desktop:** `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/verify-app/references/desktop.md`

Follow every step in that sub-guide (including spawning a verifier subagent for web/desktop per `_shared/thin-orchestrator.md`, acquiring/releasing locks, stamping with `evidence-select.sh stamp`, recording preconditions/regression rows where applicable, and writing `$AW_DIR/verification/<run-id>/pack.json` + `report.md` with `"skill": "verify-app"` and `"platform": "<web|ios|desktop>"`).

After execution completes, confirm `pack.json` exists in the exact `$RUN_DIR` returned by Step 3 (never pick the newest folder with `ls -1dt`, which can mask a crashed run behind an older pack):

```bash
RUN_DIR="<run dir returned by Step 3>"
[ -n "$RUN_DIR" ] && [ -f "${RUN_DIR%/}/pack.json" ]
```

If no `pack.json` exists (and the run was not `SKIPPED`), fail loudly and treat the run as `FAIL`.

## Step 4: Verdict, Gate & Auto-Chain

**A FAIL verdict forbids downstream PR-open / mark-ready** (`_shared/evidence-pack.md`). Name every issue found in the final reply (one line each with evidence). End both `report.md` and the final reply with:

```text
verdict: <PASS|WARN|FAIL|SKIPPED>
evidence_path: <absolute path to verification/<run-id>/ or none when SKIPPED>
```

**Auto-chain `design-verify`:** after a non-SKIPPED run, check `$AW_DIR/design/screens.json`. If it exists and has `baselines` covering any verified screen, **Invoke skill `design-verify`** with args `"--platform <platform> <verified screens>"` and report its verdict alongside yours. Otherwise skip silently.

## Rules

- **Never modify code, config, manifests, or mockups** — read-only verification.
- **Never silently guess a platform** on 0 or 2+ detected platforms — prompt once or require `--platform`.
- **Every non-SKIPPED run writes `pack.json` + `report.md`** stamped with `evidence-select.sh stamp`.
- **Always release the lock**, even on partial failure: `browser`, or the simulator with `sim-session.sh close`.

## Next steps

- `/design-verify --platform <platform>` — compare built screens against approved design mockups
- `/bugReport` — capture functional gaps surfaced during verification
- `/shipRelease` — when verdict is `PASS`, ship the verified branch

## Done checklist

Do every item before sending the final reply, even on `FAIL`, `SKIPPED`, or an early stop:

1. Platform was resolved explicitly (single match, `--platform`, named in request, or user answer on 0/2+ platforms).
2. Non-SKIPPED runs: `pack.json` and `report.md` exist under `$AW_DIR/verification/<run-id>/`, and any lock (`browser` or the simulator) is released. SKIPPED runs print `verdict: SKIPPED` and the gate's line 1.
3. Under `AW_RESULT=1`, write the file chosen by the Result block with the pack's verdict (or `FAIL`/`SKIPPED`), and your final reply (after the last tool call) opens with the `aw-result` block before any prose or `## Next steps`.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"
echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/verify-app-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

When the gate prints `AW_RESULT_SKILL=verify-app`, use `AW_RESULT_FILE` instead of the timestamped file.
Write the same JSON keys and values as the reply. For a question include `"waiting"` with a non-empty,
one-line question and the result so far. Do not ask the user interactively in this mode. Omit `waiting` on completion.

Keys: `skill` (`verify-app`), `artifacts` (absolute paths: the evidence pack directory `$AW_DIR/verification/<run-id>/` (`pack.json`, `report.md`)), `summary` (one line),
plus `evidence_path` (absolute path of the pack directory, `""` when skipped or stopped before pack); `pack` (absolute path of `pack.json`, `""` when none); `verdict` (`PASS | WARN | FAIL | SKIPPED`); `skip_reason` (the gate's line 1 when skipped, else `""`); `platform` (`web | ios | desktop`, or `""` if unresolved).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.

```aw-result
{
  "skill": "verify-app",
  "verdict": "PASS",
  "platform": "web",
  "report": "/abs/verification/run/report.md",
  "pack": "/abs/verification/run/pack.json",
  "evidence_path": "/abs/verification/run/",
  "skip_reason": "",
  "artifacts": [
    "/abs/verification/run/"
  ],
  "summary": "The book appears in the reading list."
}
```
