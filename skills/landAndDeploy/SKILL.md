---
name: landAndDeploy
description: "Use when a PR is approved or merged and the user wants it live, or asks whether a merge has deployed yet: wait for the merge, run the repo's deploy command or watch its CI deploy pipeline, probe the health URL, run the smoke checks, write a release record, then hand to /canary. Not for opening the PR or running tests (shipRelease), nor watching an already-live release (canary)."
argument-hint: "[pr#] [--wait|--no-wait] [--setup] [--skip-docs] [--schedule +3h] [--chained-from-ship]"
allowed-tools: Bash, Read, Write, Skill, Agent, AskUserQuestion
---

# Land and Deploy — Merge, Deploy, Smoke, Chain Canary

Bridges `/shipRelease` and `/canary`. Waits for PR merge, runs the user-defined deploy command or watches the CI pipeline that deploys on merge, polls health, runs smoke tests, then auto-chains `/canary`. This skill never merges a PR and never rolls a deploy back on its own: both stay the person's call.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Reads `.agentic-workflow/deploy.json` for deploy command (or CI pipeline), health URL, smoke tests, and timeout. On invocation, resolves the target PR (arg or current branch), optionally polls for merge, executes deploy, verifies health, runs smoke tests, writes a release record, and auto-invokes `/canary` on success. Skipped or `--no-deploy` callers from `/shipRelease` bypass this step entirely.

## Inputs

- PR number (positional arg). If omitted, detect from current branch via `gh pr view --json number,state,mergedAt`.
- `--wait` / `--no-wait` flag:
  - Default `--wait` when invoked from `/shipRelease` auto-chain (PR may not yet be merged at chain time)
  - Default `--no-wait` when invoked standalone (user is at the terminal, expects fast feedback)
- `--setup` flag: run interactive wizard to write `.agentic-workflow/deploy.json`, then exit.
- `--schedule +<n>h` flag (optional). Forwarded to `/canary`, which runs one more soak check after that delay. Off unless given.
- `--skip-docs` flag (optional). Propagates from `/shipRelease` and forwards to `/canary` on auto-chain, suppressing the eventual `/syncDocs` invocation downstream. This skill does not call `/syncDocs` directly — it only forwards the flag.
- `--chained-from-ship` flag (optional). Set automatically by `/shipRelease` when chaining. Activates graceful-degrade if `deploy.json` is missing, and instructs this skill to consume `$AW_DIR/releases/.pending-ship.json` (written by shipRelease Step 7) and fold its ship-phase metadata into a `## Ship Phase` subsection at the top of `deploy.md`. A CLI flag propagates reliably across the skill-invocation boundary; env vars don't.
- Config file: `.agentic-workflow/deploy.json` in project root.

## Config schema (`.agentic-workflow/deploy.json`)

```json
{
  "command": "npm run deploy:prod",
  "healthUrl": "https://example.com/health",
  "smokeTests": ["curl -fsS https://example.com/api/ping"],
  "timeout": 600,
  "journey": { "baseUrl": "https://example.com", "args": "--lenses functional,error-state" }
}
```

- `command` — shell command to run for deploy. Streamed to stdout.
- `healthUrl` — URL polled after deploy; expects 200 OK.
- `smokeTests` — array of shell commands. Each must exit 0.
- `timeout` — seconds. Used for both deploy command and health polling.
- `journey` — optional. When present, the deployed app is driven post-smoke via `/verify-app` against `baseUrl` (see Step 12).
- `mode` — optional, `"command"` (the default) or `"ci-deploy"`. A file without `mode` is a `command` file, so every existing `deploy.json` keeps working unchanged.

### `"mode": "ci-deploy"` (the repo deploys itself on merge)

Use this mode when a CI pipeline (GitHub Actions or Buildkite, often with Argo CD behind it) deploys every merge to the default branch. The skill runs no deploy command. It finds the pipeline run for the merge commit, watches it to the end and reports `deployed to <environment> at <short-sha>`.

```json
{
  "mode": "ci-deploy",
  "environment": "production",
  "ci": { "provider": "github-actions", "pipeline": "deploy-prod.yml", "branch": "main" },
  "healthUrl": "https://example.com/health",
  "smokeTests": ["curl -fsS https://example.com/api/ping"],
  "timeout": 1800
}
```

- `ci.provider` — `github-actions` or `buildkite`.
- `ci.pipeline` — GitHub Actions: the workflow file name or workflow name (`gh run list --workflow <pipeline>`). Buildkite: the pipeline slug.
- `ci.branch` — the branch the pipeline deploys from; default `main`.
- `ci.org` — Buildkite only: the organization slug.
- `ci.tokenEnv` — Buildkite only: the environment variable that holds the API token; default `BUILDKITE_API_TOKEN`. The token value never goes in the file.
- `environment` — the name printed in the report (`production`, `staging`); default `production`.
- `timeout` — seconds to wait for the pipeline run to appear and finish; default 1800.
- `command` — ignored in this mode.
- `healthUrl`, `smokeTests`, `journey` — optional; when set they run after the pipeline passes, same as in `command` mode.

**Fallback to `repo.json`.** When `.agentic-workflow/deploy.json` is absent, read the `deploy` key of `.agentic-workflow/repo.json` (`jq '.deploy // empty' .agentic-workflow/repo.json`). `repo.json` is usually committed, so only its `ci-deploy` keys are used: `mode` must be `ci-deploy`, and `smokeTests` from it are skipped with a note in `deploy.md` (shell from a tracked file never runs). Any other `mode` there counts as no config.

## --setup Wizard

When invoked with `--setup`, **Ask the user** (one question per call):

1. How does this repo deploy? Options: `I run a command` (`command` mode), `CI deploys on merge` (`ci-deploy` mode).
2. `command` mode: deploy command (e.g., `npm run deploy:prod`). `ci-deploy` mode: CI provider, pipeline name, branch (default `main`), environment name, and for Buildkite the organization slug.
3. Health URL (e.g., `https://example.com/health`; can be empty in `ci-deploy` mode)
4. Smoke test commands (comma-separated; can be empty)
5. Timeout in seconds (default 600 for `command`, 1800 for `ci-deploy`)

Write `.agentic-workflow/deploy.json` (create the dir if missing). Exit without deploying.

## Steps (normal mode)

`$AW_DIR` comes from the shared slug script; source it in every bash block that uses it (shell state does not persist):

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
```

**Long waits leave the main session.** A wait that can last more than about two minutes runs outside the main conversation, so the session never fills with poll turns. Three waits qualify: the merge wait (Step 4), the CI pipeline watch (Step 9b) and a health poll whose first probe failed (Step 10). For each one:

1. **Spawn a subagent** (tier: fast) in the background (the watcher) with a brief that names the one thing to poll, the interval, the cap and the watch log. Polling is the PR-watch-loop case of `_shared/thin-orchestrator.md`. Per `_shared/parallel-dispatch.md` rule 5, the watcher reports once, in its last message.
2. The watcher only reads: `gh pr view`, `gh run view`, `curl`. It never merges, never re-runs or cancels a pipeline, never reverts and never deploys.
3. The watcher appends its progress to `$AW_DIR/releases/.watch-<pr>.log`. It answers in the shape from `_shared/thin-orchestrator.md` "The subagent's answer": `verdict: pass | fail | blocked`, `artifact:` the watch log's absolute path, and up to 5 lines, for example `merged at 2026-12-15T10:42Z sha 3f9a1c2` or `timeout after 30m: still open`.
4. The main session reads only that answer and goes on from it. A host with no subagent tool uses **Wait, then run again** from `_shared/capabilities.md` instead: one bounded shell loop per wait (`sleep 30`, re-check, stop at the cap), never one tool call per poll.

**Long output goes to disk.** Run `deploy.command` and each `smokeTests[]` command through `aw-run` when `command -v aw-run` finds it (`aw-run -- bash -c '<command>'`): the full output stays in its run folder and the session reads the bounded summary. Without `aw-run`, redirect the output to `$AW_DIR/releases/<release-id>/deploy.log` (append, one header line per command) and read its last 50 lines.

1. If `--setup`: run wizard above and exit.

2. Resolve target PR:
   - Arg given → use it.
   - Else: `gh pr view --json number,state,mergedAt` on current branch. If no PR exists, error: "no PR on this branch; create one with /shipRelease first".

3. Determine wait mode (`--wait` vs `--no-wait`) per defaults above unless explicitly overridden.

4. If PR not merged:
   - `--wait`, `ci-deploy` mode: the pipeline deploys at merge, so read the config now (Steps 5 and 6) and, when `canary.json` exists, take the Step 8 baseline sample now into `$AW_DIR/releases/.pending-baseline.json`.
   - `--wait`: write a resumable marker `$AW_DIR/releases/.pending-deploy.json` (`{pr, branch, started_at}`) so a re-invocation resumes the same target instead of starting over. Then hand the poll to a watcher (see "Long waits leave the main session"). When `command -v aw-pr-watch` finds it, the watcher runs `aw-pr-watch --repo <owner/name> --pr <pr> --interval 30 --deadline 30` (read-only; exit 0 merged or closed, 4 deadline passed) and then one `gh pr view <pr> --json state,mergedAt,mergeCommit` for the merge SHA. Without it: `gh pr view <pr> --json state,mergedAt,mergeCommit` every 30 s, max 30 min, a progress line in the watch log every 5 min (`waiting for merge: {elapsed}/{max}`). On merge, delete the marker. On a closed-unmerged PR or the cap, stop and report it; never merge it yourself.
   - `--no-wait`: error: "PR #N not merged; pass `--wait` to poll or merge manually first".

5. Load `.agentic-workflow/deploy.json` (or the `repo.json` fallback from the config section).
   - If present: continue normally. Note the mode: `command` (no `mode` key) or `ci-deploy`.
   - If missing AND invoked with `--chained-from-ship`: print a one-line note "no deploy.json — skipping deploy step (run `/landAndDeploy --setup` to enable)" and exit gracefully with success, so first-time users aren't blocked.
   - If missing AND standalone: error and suggest `--setup`.

6. **Refuse if config is checked into git.** This check covers `deploy.json` only; the `repo.json` fallback never runs shell. Run `git ls-files --error-unmatch .agentic-workflow/deploy.json 2>/dev/null` — if it returns 0, error out: "deploy.json is committed; remove and run `/landAndDeploy --setup`. The skill executes `command` and `smokeTests[]` from this file as shell, so a tracked copy is an RCE foot-gun." Recommend adding `.agentic-workflow/deploy.json` to `.gitignore`. This refusal is the safety gate that justifies the broad Bash permission.

7. Compute release-id (CD7): `<ISO-date>-<short-sha>` where `<short-sha>` is the **merge commit SHA**. All release files live in `releases/<ISO-date>-<short-sha>/`.

8. Consume the ship handoff + capture the **pre-deploy baseline**:
   - If `--chained-from-ship`: read `$AW_DIR/releases/.pending-ship.json`, hold its metadata for the `## Ship Phase` subsection, then delete it.
   - If `.agentic-workflow/canary.json` exists: sample `errorRateUrl`, `latencyUrl` (p95), one `logSource` run and each `mcpProbes[]` entry (see `/canary`) **now, before deploying**, and persist to `releases/<release-id>/baseline.json` (`{error_rate, p95, log_anomaly_count, sampled_at}`). `/canary` reads this so a deploy-introduced regression can never become its own baseline.
   - `ci-deploy` mode: when Step 4 left `.pending-baseline.json`, move it to `releases/<release-id>/baseline.json` instead of sampling again. When the PR was already merged at start, sample at once and write `"late": true` into `baseline.json`; `/canary` then warns that the new build may be in its baseline.

9. Deploy, by mode:
   - **9a. `command` mode:** run `deploy.command` through `aw-run` (or with its output in `deploy.log`; see "Long output goes to disk"). Capture the exit code. On a non-zero exit: write `releases/<release-id>/deploy.md` with FAILED status, suggest `/rootCause`, exit.
   - **9b. `ci-deploy` mode:** run no deploy command. Hand the pipeline watch to a watcher, capped at `timeout` seconds:
     - GitHub Actions: find the run with `gh run list --workflow <ci.pipeline> --branch <ci.branch> --commit <merge-sha> --json databaseId,status,conclusion,url` (retry every 30 s until it appears), then poll `gh run view <id> --json status,conclusion,url` every 30 s until `status` is `completed`.
     - Buildkite: when a Buildkite MCP server is connected, read the build with `mcp: buildkite/buildkite_list_builds` (filter by the merge commit and `<ci.branch>`) and `buildkite_get_build` every 30 s. Otherwise poll `curl -fsS -H "Authorization: Bearer ${<ci.tokenEnv>}" "https://api.buildkite.com/v2/organizations/<ci.org>/pipelines/<ci.pipeline>/builds?commit=<merge-sha>&branch=<ci.branch>"` every 30 s until the newest build's `state` is `passed`, `failed`, `canceled` or `blocked`. An empty token variable: stop and say which variable to set.
     - The watcher's summary line is `passed <run url>`, `failed <run url> <failed job names>`, `blocked <run url>` (a manual approval step) or `timeout <what it saw last>`.
     - `passed`: record `deployed to <environment> at <short-sha>` and go on to Step 10.
     - `failed` or `canceled`: write `deploy.md` with FAILED status, the run URL and the failed job names; suggest `/rootCause`; exit.
     - `blocked` or `timeout`: mark the deploy DEGRADED with the reason and go to Step 14. Never approve, re-run or cancel the pipeline.

10. Probe `deploy.healthUrl` once. On 200 OK, go on. Otherwise hand the poll to a watcher: exponential backoff (1s, 2s, 4s, … capped at 60s between probes; max total `deploy.timeout` seconds), stop on 200 OK. No `healthUrl` (allowed in `ci-deploy` mode): skip this step and say so in `deploy.md`.
    - On timeout: mark deploy DEGRADED in the release record. Continue to smoke tests anyway.

11. Run each `deploy.smokeTests[]` command sequentially, through `aw-run` when present. Capture each exit code and the summary (or the `deploy.log` tail).
    - Any non-zero → mark deploy DEGRADED.

12. If `deploy.journey` is configured: drive the deployed app — **Invoke skill `verify-app`** with args `--base-url <journey.baseUrl> --yes <journey.args>`. A deployed desktop app is not driven here (desktop evidence runs on seeded local data, before the release). A FAIL verdict → mark deploy DEGRADED and record the evidence-pack path in `deploy.md`.

13. Write `$AW_DIR/releases/<release-id>/deploy.md`. When invoked with `--chained-from-ship`, include a `## Ship Phase` subsection at the top from the `.pending-ship.json` metadata. The merge-SHA-based release-id ensures this file lives in the same subdir as `canary.md`, so the full release (ship + deploy + canary + docs-sync) lives under one folder.
    ```markdown
    # Deploy — <release-id>
    
    **PR:** #<num>
    **Merge SHA:** <full-sha>
    **Deployed:** <ISO date>
    **Verdict:** SUCCESS | DEGRADED | FAILED
    **Mode:** command | ci-deploy

    ## Ship Phase
    <!-- Only when --chained-from-ship: folded from releases/.pending-ship.json (then deleted). -->
    - **Branch:** <branch> → <base>
    - **Tip SHA (pre-merge):** <short-sha>
    - **Test result:** passed (<N> tests)
    - **Coverage:** <percentage>% (or "not available")
    - **PR URL:** <url>

    ## Deploy command
    `<deploy.command>` — exit <code> in <duration>s (aw-run folder or deploy.log path)

    ## CI pipeline
    <!-- Only in ci-deploy mode, instead of "Deploy command". -->
    deployed to <environment> at <short-sha> — <provider> run <url>, <status> in <duration>s
    
    ## Health
    `<deploy.healthUrl>` — first OK at <Ns>, took <total>s
    
    ## Smoke tests
    | Test | Exit | Duration |
    |---|---|---|
    | <cmd> | 0 | <s> |
    
    ## Output excerpts
    <last 50 lines of deploy command output, smoke test stdout snippets>
    ```

14. Branch on verdict:
    - **SUCCESS:** auto-**Invoke skill `canary`**, passing the release-id. When this skill received `--schedule +<n>h`, forward it to `/canary` unchanged, so the soak check runs after the main window. Never add a schedule that was not asked for. If this skill received `--skip-docs` (directly or propagated from `/shipRelease`), forward `--skip-docs` to `/canary` so it suppresses its own `/syncDocs` auto-chain on HEALTHY.
    - **DEGRADED:** do NOT silently stop and never roll back on your own — **Ask the user:** "Deploy is DEGRADED ({reason}). Proceed to /canary monitoring, roll back, or stop?" Options: `Proceed to canary` (invoke `/canary` with the release-id, plus `--skip-docs` and `--schedule` when this run had them), `Roll back` (print the rollback path, `gh pr revert` or repo-specific, and stop), `Stop` (record the choice in deploy.md and exit).
    - **FAILED:** already covered in step 9.

## Outputs

- `$AW_DIR/releases/<release-id>/deploy.md`
- `$AW_DIR/releases/<release-id>/baseline.json` (pre-deploy metrics for `/canary`)
- `$AW_DIR/releases/<release-id>/deploy.log` (only when `aw-run` is missing) and `$AW_DIR/releases/.watch-<pr>.log` (the watcher's progress)
- Consumes + deletes `releases/.pending-ship.json`; `deploy.md` is read by `/canary` (baseline window) and globbed by `/weeklyRetro`
- `.agentic-workflow/deploy.json` (only on `--setup`)

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/canary` — auto-chained on SUCCESS
- `/rootCause` — if deploy or smoke fails
- `/shipRelease --no-deploy` — for next time if you want to skip the auto-chain (e.g., release-branch workflow)

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/landAndDeploy-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`landAndDeploy`), `artifacts` (absolute paths: `$AW_DIR/releases/<release-id>/deploy.md` and `baseline.json`), `summary` (one line),
plus `release_id` (the release id); `verdict` (`SUCCESS | DEGRADED | FAILED`, the deploy verdict).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
