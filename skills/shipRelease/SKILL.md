---
name: shipRelease
description: "Use when a branch is finished and the person wants it out the door: sync it with the base branch, run the tests, check coverage, then publish the branch and create the pull request, and hand off to landAndDeploy (skip with --no-deploy). Not for waiting on a merge or deploying a PR that is already open (landAndDeploy), or watching a live release (canary)."
argument-hint: "[--base main] [--skip-docs] [--no-deploy] [--no-champion] [--min-coverage <pct>]"
allowed-tools: Bash(git *), Bash(gh *), Bash(npm *), Bash(npx *), Bash(pytest *), Bash(cargo *), Bash(go *), Bash(bundle *), Bash(coverage *), Bash(aw-run *), Bash(ls *), Bash(cat *), Bash(mkdir *), Bash(test *), Bash(SHARED_DIR=*), Bash(open_prs=*), Bash(source *), Bash(bash *), Read, Write, Glob, Grep, Skill, AskUserQuestion
---
<!-- MEMORY: SKIP -->

# Ship Release

Syncs your branch, runs tests, audits coverage, pushes, opens a PR, and optionally invokes `/syncDocs`.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## What runs in subagents

This skill follows `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/thin-orchestrator.md`. Two parts run in subagents, and this run reads only their short answers:

1. Steps 3 to 4.5 (tests, coverage, app verification): one subagent, below.
2. Step 6.5 (the PR watch): `/prChampion` in a subagent.

A host with no subagent tool runs them in this session. Test and CI output then still goes to a file first (`aw-run`, or a redirect), never whole into the reply.

## Step 1: Pre-flight Checks

1. Confirm the working tree is clean:
   ```bash
   git status --porcelain
   ```
   If the output is non-empty, **stop** and ask the user to commit or stash their changes before continuing.

2. Parse arguments:
   - `--base <branch>` — the base branch to sync with and target for the PR. Default: `main`.
   - `--skip-docs` — if present, skip the `/syncDocs` invocation in the final auto-chain step.
   - `--no-deploy` — if present, skip the `/landAndDeploy` auto-chain (Step 7) and fall through directly to `/syncDocs`. Use for release-branch workflows where merge happens elsewhere or deployment is manual.
   - `--no-champion` — if present, skip the PR champion loop (Step 6.5).
   - Both `--no-deploy` and `--no-champion`: the run ends after the push and the PR. See [Stop after the PR](#stop-after-the-pr).
   - `--min-coverage <pct>` — optional. If coverage is measurable and below this threshold, **stop** before push and report.

3. Derive the current branch name:
   ```bash
   git branch --show-current
   ```
   If on `main` (or the same as `--base`), **stop** and tell the user: "You are on the base branch. Check out a feature branch first."

## Step 2: Sync

Fetch the latest from origin and check for an open PR. With an open PR, merge the base branch. Without one, rebase on it:

```bash
git fetch origin &&
open_prs="$(gh pr list --head {branch} --state open --json number,url,baseRefName)" &&
case "$open_prs" in
  "[]") git rebase origin/{base} ;;
  *'"baseRefName":"{base}"'*) git merge --no-edit origin/{base} ;;
  *) echo "The open PR has another base: $open_prs" >&2; false ;;
esac
```

A PR means the branch is already on origin. A rebase rewrites those commits, and origin then rejects the plain push in Step 5. A merge keeps them, so the push fast-forwards and the review comments keep their commits.

A non-zero exit **stops** the release:

- **Conflicts:** name the conflicted files (`git diff --name-only --diff-filter=U`) and leave them as they are. Do **not** attempt to auto-resolve conflicts. Tell the user:
  > "{Merge | Rebase} conflicts detected in {files}. Resolve them manually, then run `/shipRelease` again. To back out: `git {merge | rebase} --abort`."
- **The open PR has another base** (a stacked PR): nothing was changed. Name that base and tell the user to run `/shipRelease --base <that base>`.
- **`git fetch` or `gh` failed:** report the error. Never guess that no PR is open.

## Steps 3 to 4.5 in one subagent

**Spawn a subagent** (tier: default) with Steps 3, 4 and 4.5 below as its brief, plus the base branch and `--min-coverage`. It writes the full test and coverage output under `$AW_DIR/releases/` and answers in this shape:

```text
verdict: pass | fail | blocked
artifact: <absolute path of the test log>
tests: <runner>, <N> passed, <M> failed | n/a
coverage: <pct>% | not available; files below 80%: <list or none>
verification: <evidence pack path and verdict | n/a (no UI or route changes)>
```

A `fail` stops the release here, with the subagent's lines and the log path in the report. Steps 5 to 9 read only these lines.

## Step 3: Test

Resolve the shared dir from this skill's own symlink, then detect the runner:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
```

Read `$SHARED_DIR/test-runner-detection.md` and set `TEST_CMD` from its runner table. If no runner is detected, report "tests: n/a — excluded from scoring" and continue (never score an undetected runner as a failure).

Run `TEST_CMD` through `aw-run -- <TEST_CMD>` (or redirect it to a file under `$AW_DIR/releases/`). If **any tests fail**, **stop** and report:
- Which test runner was used
- The path of the failure output and its failing lines
- A summary of which tests failed

Do not proceed to push or PR creation on test failure.

## Step 4: Coverage Audit

Set `COVERAGE_CMD` from the coverage table in `$SHARED_DIR/test-runner-detection.md` (already read in Step 3).

If coverage tooling is available:
- Run `COVERAGE_CMD` through `aw-run -- <COVERAGE_CMD>` (or redirect it to a file under `$AW_DIR/releases/`) and report the overall coverage percentage. Find the total and the per-file lines with `aw-run show <run folder> --grep RE`, never the whole report.
- List any files below 80% coverage as warnings (do not fail the release for low coverage).
- If `--min-coverage` was passed and overall coverage is below it, **stop** and report the shortfall.

If no coverage tools are detected, note "Coverage: not available" and continue.

## Step 4.5: App Verification (user-facing diffs)

Check whether the diff touches UI or routes:

```bash
git diff origin/{base}..HEAD --name-only
```

If any changed file is a UI component, page, route, template, or stylesheet:

1. **Invoke skill `verify-app`** with args `--yes auto` — auto mode infers screens from the diff; `--yes` skips the confirmation re-prompt. A `FAIL` verdict **blocks the push**: stop and report the evidence-pack path.
   For a desktop UI change (`_shared/platform-detection.md`) this runs `verify-desktop`: the real app on seeded data against its mockups. A desktop UI diff with no desktop evidence pack blocks the push.
2. **Baseline check:** if `$AW_DIR/design/screens.json` exists and any of its screens match the changed files/routes, also **Invoke skill `design-verify`**. A FAIL diff (>10%) blocks the push. A desktop UI change always gets `design-verify` (its mockups come from the repo's screens manifest, not `screens.json`); any FAIL blocks the push.

If the diff is not user-facing, note "verification: n/a (no UI/route changes)" and continue.

## Step 5: Push

Push the branch to origin:

```bash
git push origin {branch}
```

If the push fails (e.g., rejected due to non-fast-forward), report the error and stop. Never force the push: origin has commits that this branch lacks, from someone else or from before a rebase.

## Step 6: Open PR

**Duplicate check first.** If a PR already exists for this branch, keep its number and URL for the report, skip creation and leave its draft state as it is in this step. Still pick the evidence pack below, because Step 6.5 and Step 7 read it:
```bash
gh pr list --head {branch} --base {base} --json number,url
```

Build the PR body from the template in `$SHARED_DIR/pr-body.md` (read it; re-source `SHARED_DIR` as in Step 3 — shell state does not persist between shell calls):

- `## Summary` — commits since divergence: `git log origin/{base}..HEAD --format="- %s" --no-merges`, plus the "why".
- `## Evidence` — pull the **verification pack of this branch**:
  ```bash
  source "$SHARED_DIR/repo-slug.sh"
  bash "$SHARED_DIR/scripts/evidence-select.sh" pick --root "$AW_DIR/verification" --cwd .
  ```
  It prints a pack only when the pack's record names this PR, its head commit, or its branch (a default branch matches by head commit only) (`$SHARED_DIR/evidence-pack.md`, "The pack of a PR"). No output: no pack proves this branch, or `gh` is down or logged out (a pack that names the PR's number then matches nothing: run `gh auth status`, then pick again). Then the section says `No verification pack for this branch.`, and the pack counts as missing for the draft-only rule below. Never embed the newest pack in its place: it can prove another branch.
  Embed the pack's `evidence` text per `$SHARED_DIR/evidence-pack.md`: the verdict line, journey table, mockup diff %, and cross-check raw output — plus artifact paths. Never just a pointer.
- `## Tests` — runner + counts from Step 3. `## Coverage` — % from Step 4 (or "not available") + files below 80%.
- `## Key decisions` / `## Review resolution` per the template (`None.` when empty).

**Draft-only rule (CD13):** if the diff is user-facing (Step 4.5) and the verification pack is **missing or its verdict is FAIL**, do NOT open a ready PR — create it with `--draft` and a warning checkbox noting the missing/failed evidence.

Write the body to `$AW_DIR/releases/pr-body-<branch with / replaced by ->.md` and keep it after the PR exists. Check it when the validator accepts that flag: run `sindri library validate --help` first. When `sindri` is missing, or its help does not list `--pr-body`, or the validate call exits 2, print `PR body check skipped: <reason>` and go on. Otherwise run `sindri library validate --pr-body <body.md>`, fix every error it names in the body and run it again. A body that still has errors after 3 passes is a blocker: stop and report them.

Create the PR with `gh pr create --base {base} --head {branch} --title "{branch}" --body-file <body.md>` (adding `--draft` when the rule above applies). Capture the PR URL and number for the report and the next step.

## Step 6.5: PR champion

Unless the run has `--no-champion`, **Spawn a subagent** (tier: default) whose brief is **Invoke skill `prChampion`** with args `<pr> --ready`. It reviews once, marks the PR ready, then watches CI, review bots, threads and conflicts until all four HEAD gates hold. It never merges.

- A draft under the draft-only rule (Step 6) gets no `--ready`: one opened by this run, or one that was already open while this run's pack is missing or FAIL. It stays a draft, and the subagent reports `held as draft`. Say why in the report.
- The subagent answers with one line: `merge-ready at <sha>`, `held as draft at <sha>`, or a blocker with what is open. Read nothing else from it.
- Then read Sindri's readiness decision once and put its line in the report: `bash "$SHARED_DIR/scripts/readiness-observe.sh" "<pr url>" "$AW_DIR/releases/<pr>-readiness.json"`. It prints `readiness (observe): held at <sha>: <codes>`, `ready at <sha>` or `unavailable (...)`. It is observe only. It never changes the draft-only rule, the champion's `--ready` or the go-on rule below. Acting on it waits for the project proof reader and a pilot (issue 5222).
- Go on to Step 7 only after `merge-ready at <sha>` (or `held as draft`). A blocker or a timeout stops the release here: report the subagent's lines and skip Step 7.

`/landAndDeploy --wait` waits for the human merge, so the two do not fight.

### Stop after the PR

With `--no-champion`, skip all of Step 6.5, the readiness line too. With `--no-deploy` as well, skip Step 7 and write no `.pending-ship.json`. Then only Step 8 and the report are left. The PR keeps its draft state, and nothing watches it.

A caller that runs the next step itself uses this, such as a board with a Ship column and then a Champion column. The caller gets the PR number, URL and tip SHA from the report and starts `/prChampion <pr>` on its own. Such a caller also passes `--skip-docs`. Without it Step 8 runs `/syncDocs`, which moves the checkout to a docs branch and opens a second PR.

## Step 7: Auto-chain `/landAndDeploy`

Unless `--no-deploy` was passed, first write the structured ship→deploy handoff (read + deleted by `/landAndDeploy`):

```bash
source "$SHARED_DIR/repo-slug.sh"
mkdir -p "$AW_DIR/releases"
cat > "$AW_DIR/releases/.pending-ship.json" <<EOF
{ "branch": "{branch}", "base": "{base}", "tip_sha": "{short-sha}",
  "pr": {number}, "pr_url": "{url}", "tests": "passed ({N} tests)",
  "coverage": "{pct}% | not available", "evidence_pack": "{the pack dir Step 6 picked, or null}",
  "shipped_at": "{ISO timestamp}" }
EOF
```

Then **Invoke skill `landAndDeploy`** with args `--wait --chained-from-ship`, passing the PR number captured in Step 6. If the user passed `--skip-docs` to `shipRelease`, also pass `--skip-docs` to `/landAndDeploy`.

The `--chained-from-ship` flag tells `/landAndDeploy` to graceful-degrade if `deploy.json` is missing (a first-time user's `shipRelease` shouldn't hard-fail because the deploy wizard hasn't been run yet). It also tells `/landAndDeploy` to fold the ship-phase metadata from `.pending-ship.json` into its `deploy.md` output rather than it being written by `shipRelease`.

The `--wait` flag tells `/landAndDeploy` to poll for merge before deploying — so this step works correctly even though the PR may not yet be merged at the moment `shipRelease` completes.

The `--skip-docs` flag propagates through the entire chain: `shipRelease → landAndDeploy → canary → syncDocs`. Both `/landAndDeploy` and `/canary` forward the flag; `/canary` suppresses its own auto-`/syncDocs` invocation when the flag is set.

On successful deploy, `/landAndDeploy` auto-chains `/canary`, which on a `HEALTHY` verdict auto-chains `/syncDocs` (unless `--skip-docs` was propagated). The full chain becomes:

```
shipRelease → landAndDeploy → canary → syncDocs
```

If `--no-deploy` was passed, skip this step entirely and fall through to Step 8 (direct `/syncDocs` invocation). Use `--no-deploy` for release-branch workflows where merge happens elsewhere or deployment is manual.

Record whether the deploy chain was started or skipped, and whether `--skip-docs` was forwarded.

## Step 8: Invoke /syncDocs (fallback)

If Step 7 was skipped (because `--no-deploy` was passed) and `--skip-docs` was **not** passed, invoke the `/syncDocs` skill directly to update documentation:

```
/syncDocs
```

If Step 7 ran, do **not** invoke `/syncDocs` here — the `canary → syncDocs` chain runs it.

If `--skip-docs` was passed, skip this step.

Record whether docs were updated, deferred to the canary chain, or skipped.

## Step 9: Report

**Release record handoff.** The canonical release-id scheme (CD7) is `<ISO-date>-<short-sha>`, one dir per release: `releases/<ISO-date>-<short-sha>/`. In the default chain the short SHA is the **merge commit SHA**, generated by `/landAndDeploy` — the canonical post-merge identifier `/canary` also uses. shipRelease cannot know the merge SHA at push time (especially for squash merges), so:

- **Default chain (`/landAndDeploy` is invoked in Step 7):** do **NOT** write a separate `ship.md` here. The ship-phase metadata travels via `releases/.pending-ship.json` (Step 7); `/landAndDeploy` folds it into a `## Ship Phase` subsection at the top of its `deploy.md`. This guarantees `deploy.md` and `canary.md` always live in the same `releases/<ISO-date>-<short-sha>/` subdir — no split across two dirs when tip-SHA ≠ merge-SHA.

- **`--no-deploy` invocation (Step 7 skipped):** since no `/landAndDeploy` will run, shipRelease writes a standalone ship summary to `$AW_DIR/releases/<ISO-date>-<tip-short-sha>/ship.md` — same CD7 id form, using the **tip SHA** since no merge SHA exists yet (e.g. `2026-05-15-a1b2c3d`). Deploy information will not be available.

  ```markdown
  # Release: {branch}

  - **Release ID:** {ISO-date}-{tip-short-sha}
  - **Date:** {ISO timestamp}
  - **Base:** {base}
  - **Branch:** {branch}
  - **Tip SHA:** {short-sha}
  - **Test result:** passed ({N} tests)
  - **Coverage:** {percentage}% (or "not available")
  - **Files below 80%:** {list or "none"}
  - **PR:** {url}
  - **Deploy chain:** skipped (--no-deploy)
  - **--skip-docs forwarded:** n/a (no deploy chain)
  - **Docs updated:** {yes / skipped}
  ```

Print a summary to the user:

```
Release shipped!
  Branch:  {branch} → {base}
  Tests:   passed
  PR:      #{number} {url}
  Tip:     {tip sha}
  Deploy:  {chained via /landAndDeploy --wait --chained-from-ship | skipped (--no-deploy)}
  Docs:    {updated | deferred to canary chain | skipped}
  Report:  {handed to /landAndDeploy via .pending-ship.json | $AW_DIR/releases/{ISO-date}-{tip-short-sha}/ship.md}
```

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- (auto) `/prChampion` — run in a subagent after PR creation, until `merge-ready at <sha>` (skip with `--no-champion`)
- (auto) `/landAndDeploy` — chained after `merge-ready`, polls for merge then deploys (skip with `--no-deploy`)
- (auto) `/canary` — chained by `/landAndDeploy` on successful deploy
- (auto) `/syncDocs` — chained by `/canary` on `HEALTHY` verdict (or directly by `shipRelease` if `--no-deploy`)

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/shipRelease-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`shipRelease`), `artifacts` (absolute paths: `$AW_DIR/releases/<id>/ship.md` and `.pending-ship.json` when the deploy chain follows), `summary` (one line),
plus `pr` (PR number); `pr_url` (PR URL); `draft` (true when the PR was opened as a draft); `tip_sha` (branch tip sha).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
