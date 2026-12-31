---
name: bugHunt
description: Fix-and-verify loop with atomic commits and regression test generation. Three tiers — quick (lint+typecheck), standard (unit+integration), exhaustive (full suite + edge cases).
argument-hint: "[--tier quick|standard|exhaustive] [--from-report <path> --item N] [--from-investigation <path>] [--depth N] [bug-description-or-test-command]"
allowed-tools: Bash(git *), Bash(npm *), Bash(npx *), Bash(pytest *), Bash(cargo *), Bash(go *), Bash(bundle *), Bash(coverage *), Bash(aw-run *), Bash(SHARED_DIR=*), Bash(source *), Bash(bash *), Bash(cat *), Bash(echo *), Bash(mkdir *), Bash(ls *), Agent, Read, Write, Edit, Glob, Grep, Skill, AskUserQuestion
---

# Bug Hunt

Fix-and-verify loop with atomic commits, regression test generation, and tiered verification.

**bugHunt or bugFixOrchestrator.** bugHunt is a local loop on the current branch: reproduce, fix, commit, verify, report. It opens no PR and runs no resolution check. Use `/bugFixOrchestrator` when a ticket (a Linear ID or a pasted report) has to end as a proven PR. That skill freezes the failing check, runs `/rootCause`, and has `judge` confirm the fix solves the reported problem.

**Context.** This skill follows `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/thin-orchestrator.md`: the session keeps the loop state, the fix and the report. A wide code search, a full-suite run and the app check run in subagents or through `aw-run`. Each comes back as a file path and at most 5 lines. Long runs use `capabilities.md` "Run a command with long output": `aw-run -- <command...>`, then `aw-run show <run folder> --grep RE` for the lines you need. A host without `aw-run` redirects the output to a file under `$AW_DIR/qa/` and reads its last 50 lines.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Step 1: Parse Arguments

Parse the argument string for:
- **Tier flag:** `--tier quick`, `--tier standard`, or `--tier exhaustive`. Default: `standard`.
- **`--from-report <path> --item N`** — entry from a `/bugReport` report: Read `<path>` and take row N of its `## Bugs` table as the bug description (severity, file, line, description). No manual re-description needed.
- **`--from-investigation <path>`** — entry from a `/rootCause` handoff (`investigations/<slug>/handoff.md`): Read `<path>` and adopt its root cause, module boundary, and repro command/journey. Skip re-deriving anything the handoff already answers in Steps 2–3.
- **`--depth N`** — dispatch-chain depth guard (default 0). If N ≥ 2, do not dispatch any sub-skill from this run — report instead. When dispatching, pass `--depth N+1`.
- **Bug description or test command:** Everything after the flags (or the entire argument if no flag).

Tier definitions:
| Tier | Verification scope |
|------|-------------------|
| `quick` | Lint + typecheck only |
| `standard` | Specific test file + related test files |
| `exhaustive` | Full test suite + additional edge case tests |

## Step 2: Reproduce

Confirm the bug exists before attempting a fix.

1. **Detect the runner** per `skills/_shared/test-runner-detection.md` (sets `TEST_CMD`). An undetected runner is "n/a" — fall back to the app path below; missing tooling is never itself the bug.
2. **If argument contains a test command** (e.g., `npm test -- path/to/test`), run it directly.
3. **If argument is a description**, search files to find related test files and **list every candidate test first** (file + why it matched) before running any. Then run the candidates, best match first.
4. **Capture the failure output.** Run each candidate through `aw-run -- <test command>` and keep the run folder for the report. If no candidate fails, do NOT conclude non-reproduction yet:
   - Show the full candidate list you tried.
   - For user-facing symptoms, try the app path: **Invoke skill `verify-app`** with args `--yes --journey <repro steps from the description>` (for a desktop app it runs the real app on seeded data).
   - Only after both routes pass, **Ask the user** whether they can provide more detail / a failing command, or wants to stop.

## Step 3: Locate

Find the bug in the source code.

1. **Spawn a subagent** (tier: fast) to search the codebase, read-only. Its brief: the failure lines from Step 2 (error messages, stack-trace function names, module paths), the run folder path, and the output file `$AW_DIR/qa/<slug>-locate.md`. It lists every candidate `file:line` with why it matches, writes them to that file, and answers in the `thin-orchestrator.md` shape. With `--from-investigation`, skip it: the handoff already names the defect.
2. Read only the files its answer names, starting with the best match. Trace the logic to identify the defect.
3. Search again yourself only when the candidates don't explain the failure.

## Step 3.6: Prevent the Class

Once the defect is located and before choosing a fix, read `$SHARED_DIR/prevent-the-class.md` and ask its question:

> How can we prevent this class of bugs from happening again—not just fix this instance? Consider enforceable constraints such as lint rules, analyzers, type/API design, shared primitives, state-machine or architecture changes, and checks that catch other instances of the same failure.

Follow steps 1-4 of that file (name the class and invariant, search for the other instances, pick the smallest mechanism, keep mitigation apart from prevention) and write the handoff block (Failure class, Invariant, Affected scope, Prevention decision, Mitigation, Proof). With `--from-investigation`, adopt the handoff's block instead of redoing it; if it has none, write it now.

## Step 4: Fix

Implement the fix and commit atomically.

1. **Edit the source file(s)** to fix the bug, shaped by the Step 3.6 decision: the chosen mechanism beside the instance fix, or the instance fix plus the recorded follow-up. Keep changes minimal — fix the identified defect and build only the mechanism that decision names; label a stopgap as mitigation.
2. **Commit the fix:**
   ```bash
   git add <changed-files>
   git commit -m "fix: <short description of what was fixed>"
   ```

## Step 5: Generate Regression Test

Write a test that guards against this bug recurring.

1. **Identify the correct test file.** If a related test file exists, add the test there. Otherwise, create a new test file following the project's test conventions.
2. **Write a test** that:
   - Would **fail** on the original buggy code
   - **Passes** on the fixed code
   - Tests the specific edge case or condition that triggered the bug

   A test with one fixture is the instance's proof, not the class's. The mechanism's own proof (Step 3.6: a second representative bad instance rejected, or more than one case run) is separate and goes in the report, unless the decision is "existing guard" or "deferred: <link>".
3. **Commit the test:**
   ```bash
   git add <test-files>
   git commit -m "test: regression test for <short description>"
   ```

## Step 6: Verify by Tier

Detect `TEST_CMD` per `skills/_shared/test-runner-detection.md` (re-detect in each bash block — shell state does not persist). Undetected tooling reports "n/a", never a failure.

Every tier runs its commands through `aw-run -- <command>`. Keep each run folder; the report names them.

### Tier: quick
Lint + typecheck only, using the project's configured tools (JS example: `npm run lint || npx eslint .`, `npm run typecheck || npx tsc --noEmit`; use the detected stack's equivalents otherwise). Unconfigured ⇒ "n/a".

### Tier: standard
Run the originally failing test, plus related test files (same directory or importing the fixed module): `$TEST_CMD <test-file>` then `$TEST_CMD <related-test-files>`.

### Tier: exhaustive
**Spawn a subagent** (tier: default) to run the full suite. Its brief: the fix commits, `TEST_CMD`, and the output file `$AW_DIR/qa/<slug>-exhaustive.md`. It runs `aw-run -- $TEST_CMD`, then writes and runs the edge-case tests it finds for the fixed code. It answers in the `thin-orchestrator.md` shape: `verdict: pass | fail`, the file path, and up to 5 lines naming failing tests and the edge cases added. A host with no subagent tool runs `aw-run -- $TEST_CMD` in this session and reads only the summary.

**Step 6.5 is mandatory for user-facing fixes** at this tier.

### Step 6.5: Verify in the running app (user-facing fixes)

If the fix touches user-facing code (routes, components, views, templates, styles), **Spawn a subagent** (tier: default) whose brief is:

> **Invoke skill `verify-app`** with args `--yes --journey <the repro steps from Step 2, as the journey>`, then answer in the `thin-orchestrator.md` shape with the evidence pack's `pack.json` path as the artifact.

Browser driving, DOM snapshots and screenshots stay in that subagent (`thin-orchestrator.md`, "Runs in a subagent", item 1). A host with no subagent tool invokes `verify-app` here.

- Recommended at `standard` tier; **mandated** at `exhaustive` tier — do not report `fixed` there without it.
- For a desktop UI fix this is the desktop evidence pack (`verify-app --platform desktop`: real app on seeded data, screens judged against their mockups).
- Record the resulting evidence pack (`skills/_shared/evidence-pack.md`) for the report:
  ```bash
  SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
  source "$SHARED_DIR/repo-slug.sh"
  bash "$SHARED_DIR/scripts/evidence-select.sh" pick --root "$AW_DIR/verification" --cwd .
  ```
  It prints the newest pack whose record names this fix's open PR, its head commit, or its branch (a default branch matches by head commit only). No output: this fix has no pack. Report `Evidence pack: none recorded for this branch`, never another branch's pack.
- A `FAIL` verdict in the pack counts as verification failure → Step 7.

## Step 7: Loop on Failure

If verification fails:

1. **Persist and check the iteration counter** (survives context loss — never track it only in your head):
   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   source "$SHARED_DIR/repo-slug.sh"
   mkdir -p "$AW_DIR/qa"
   COUNTER_FILE="$AW_DIR/qa/.bughunt-attempts-<slug>"
   ATTEMPT=$(( $(cat "$COUNTER_FILE" 2>/dev/null || echo 0) + 1 ))
   echo "$ATTEMPT" > "$COUNTER_FILE"
   echo "attempt $ATTEMPT/3"
   ```
   If `ATTEMPT` ≥ 3 (max), skip to Step 8 with status `unfixed`.
2. **Analyze the new failure.** Read the output, determine if it is the same bug or a new issue introduced by the fix.
3. **Go back to Step 4.** Revert the broken fix if necessary (`git revert HEAD` or edit), then re-implement.

## Step 8: Write QA Report

Write the report to `$AW_DIR/qa/{timestamp}-{slug}.md` where:
- `{timestamp}` is `YYYYMMDD-HHmmss` format
- `{slug}` is a short kebab-case summary of the bug (max 40 chars)

Report format:

```markdown
# Bug Hunt Report: {short description}

**Date:** {ISO timestamp}
**Tier:** {quick | standard | exhaustive}
**Status:** {fixed | unfixed}
**Attempts:** {n}/3

## Bug Description

{Original bug description or failing command}

## Root Cause

{What was actually wrong and why}

## Fix Summary

{Description of the fix}

### Changed Files
- `{file}:{line}` — {what changed}

### Commits
- `{sha}` — fix: {description}
- `{sha}` — test: regression test for {description}

## Regression Test

**File:** `{test-file-path}`
**Test name:** `{test name or describe block}`

## Failure class
{one sentence: the mistake that can recur}

## Invariant
{one sentence: what should always hold}

## Affected scope
{other instances, file:line each, or "searched <how>, none found"}

## Prevention decision
{existing guard <which> | new mechanism <which> | deferred: <follow-up link>}, and why it covers the class

## Mitigation
{the instance fix and any stopgap, or "none"}

## Proof
- Original failure: {the failing check, red before, green after}
- Prevention: {the mechanism's own proof, or "deferred"}

## Verification Results

**Tier:** {tier}
**Result:** {pass | fail}

{Command output summary}

## Evidence

- **Runner:** {TEST_CMD or "n/a — no runner detected"}
- **Verification output:** {key lines from the tier run, and the `aw-run` folder or output file}
- **Evidence pack:** {`$AW_DIR/verification/<run-id>/pack.json` from Step 6.5, or "n/a — not a user-facing fix"}
- **Pack verdict:** {PASS | WARN | FAIL | n/a}
```

## Step 9: Report to User

```
Bug hunt complete.

Status: {fixed | unfixed}
Tier: {tier}
Attempts: {n}/3
Root cause: {one-line summary}
Fix: {commit sha} — fix: {description}
Test: {commit sha} — test: regression test for {description}
Original bug: {the check's before and after}
Class prevention: {what was built and its proof | existing guard <which> | none built}
Deferred: {follow-ups with links | none}
Report: $AW_DIR/qa/{filename}
Evidence: {pack path or "n/a"}
```

### Sub-skill Dispatch

If the fix-and-verify loop ends with status `unfixed` (all hypotheses exhausted) **and** the depth guard allows (`--depth` < 2):
> **Invoke skill `bugReport`** with args `--depth <N+1> <scope>`

Do not invoke bugReport on success — bugHunt's own Step 8 report is sufficient. At depth ≥ 2, report only.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/review` — verify fixes pass code review
- `/shipRelease` — if all bugs are fixed and tests pass
- `/weeklyRetro` — if this was part of a larger debugging push

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/bugHunt-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`bugHunt`), `artifacts` (absolute paths: the QA report `$AW_DIR/qa/<timestamp>-<slug>.md` and the files the fixes changed), `summary` (one line),
plus `tier` (`quick | standard | exhaustive`); `fixed` (count of bugs fixed); `remaining` (count of bugs left open).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
