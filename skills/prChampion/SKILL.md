---
name: prChampion
description: "Use when an open pull request has to reach merge-ready: get CI green on GitHub Actions or Buildkite, clear merge conflicts, wait for review bots on the latest commit, close every open thread, then report merge-ready at the head sha. Never merges. Not for opening the PR (shipRelease), only fixing saved review findings (addressReview), or deploying after the merge (landAndDeploy)."
argument-hint: "[pr-number-or-url] [--ready] [--label <csv>] [--skip-initial-review] [--interval <sec>] [--max-hours <n>] [--ci-wait <min>]"
allowed-tools: Bash(git *), Bash(gh *), Bash(bash *), Bash(aw-pr-watch *), Bash(aw-meta *), Bash(aw-run *), Bash(bk *), Bash(curl *), Bash(jq *), Bash(SHARED_DIR=*), Bash(source *), Bash(mkdir *), Bash(cat *), Bash(test *), Bash(date *), Bash(sleep *), Agent, Read, Write, Edit, Glob, Grep, Skill, AskUserQuestion, Monitor
---
<!-- MEMORY: SKIP -->

# PR Champion

Takes one open PR to `merge-ready at <sha>` and stops for the human merge. It fixes red CI, conflicts and review threads on the way.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: merge-ready, merged, closed, blocked, timed out or refused. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

The run **never merges**. Never run `gh pr merge`, `gh pr merge --auto` or a merge mutation. Merging is the human's step; `/landAndDeploy --wait` waits for it.

## Who calls it

- A person, on any open PR: `/prChampion 412`, or no argument for the PR of the current branch.
- `shipRelease`, `bugFixOrchestrator` and `specToProvenPR`, after they open a PR. Each one runs this skill in a subagent (`skills/_shared/thin-orchestrator.md`, rule 4). The caller then reads only the final report.

This skill follows `thin-orchestrator.md` itself. CI logs, diffs and fixes go to subagents and files under `$AW_DIR/pr-champion/`. This run keeps only the gate lines and the subagents' short answers.

**No subagent tool.** A subagent can't spawn subagents on most hosts, and some evals turn the tool off. Then do each fix in this run, one at a time. Still write every log to its file first, and read only the failing lines (`rg -n`, `sed -n`).

## Arguments

| Argument | Meaning | Default |
|----------|---------|---------|
| `pr-number-or-url` | the PR to champion | the open PR whose head is the current branch (`gh pr view --json number`) |
| `--ready` | mark a draft PR ready in Step 2 | callers pass it; a person's run on a draft asks first |
| `--label <csv>` | labels to add in Step 2, before the watch | none |
| `--skip-initial-review` | skip Step 1 | off |
| `--interval <sec>` | wait between passes | `AW_CHAMPION_INTERVAL`, else 300 |
| `--max-hours <n>` | stop with a timeout report after this long | 8 |
| `--ci-wait <min>` | how long CI may give no verdict on a head before the local gate stands in ([below](#when-ci-has-no-verdict)) | 30 |

A caller that holds a PR as a draft (shipRelease's draft-only rule: evidence missing or failed) leaves out `--ready`. The PR stays a draft, and the final report says `held as draft` in place of `merge-ready`.

## Step 0: Find the PR, its worktree and the state file

Re-source `SHARED_DIR` and `repo-slug.sh` in every shell call; shell state does not persist.

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
OUT="$AW_DIR/pr-champion" && mkdir -p "$OUT"
gh pr view "$PR" --json number,url,state,isDraft,title,headRefName,headRefOid,baseRefName > "$OUT/$PR-view.json"
gh repo view --json nameWithOwner -q .nameWithOwner   # OWNER/NAME for the gh api calls
git worktree list --porcelain                          # the worktree whose branch is the PR's headRefName
```

1. The PR's `state` is `MERGED` or `CLOSED`: report that and stop.
2. **Under Sindri (`AW_SINDRI_WORKTREE` or `AW_SANDBOX=1`):** NEVER `cd` into or run `git -C` on another worktree from `git worktree list` (sibling worktrees are outside the sandbox and fail with `Operation not permitted`), and NEVER run `sindri worktree create` or `git worktree add`. Set `WT="${AW_SINDRI_WORKTREE:-$PWD}"` directly — Sindri starts this worktree at the PR's head commit on its own local branch (`$AW_SINDRI_BRANCH`) and exposes the PR's remote head branch in `$AW_SINDRI_PR_BRANCH` (when known). If `git -C "$WT" rev-parse HEAD` is behind `headRefOid`, sync in place without touching read-only `refs/remotes`: `git -C "$WT" fetch --no-tags --refmap="" origin "<headRefName>" && git -C "$WT" merge --ff-only FETCH_HEAD`. Skip item 3 below and go straight to item 4.
3. **Outside Sindri:** Set `WT` to the worktree that has the head branch checked out. Use the current directory when it is on that branch.
4. No worktree holds the branch (`full` mode only, outside Sindri): run `git fetch origin <head>`, then make the tree with the two blocks below. Under `readonly`, use the current directory and say so.

   Ask Sindri first, in a Bash call of its own:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
# The base is the tip of the branch itself, so Sindri checks the PR branch out as it is: the local branch when there is one, else the fetched one.
BASE=origin/<head>; git show-ref --verify --quiet refs/heads/<head> && BASE=<head>
"$SHARED_DIR/sindri-worktree.sh" create <head> "$BASE"; echo "exit $?"
```

   - `exit 0`: the printed path is `WT`. When Sindri made the local branch from `origin/<head>`, set its upstream: `git -C <WT> branch --set-upstream-to=origin/<head>`.
   - `exit 3`: the repo is not Sindri-profiled and nothing was made. Run the second block.
   - Any other exit: report the message and stop.

   Only after `exit 3`, run the git fallback as a **separate** Bash call. Never join the two blocks: the worktree hook reads the whole text of a Bash call before it runs. In a profiled repo it denies a call that holds a `git worktree add` anywhere, so the helper would never start. Shell variables don't survive between calls, so this block sets its own:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
WT=$("$SHARED_DIR/worktree-path.sh" pr-<n>) && git worktree add "$WT" <head> && echo "$WT"
```

   It prints the path, which is `WT`.
5. Read or create the state file `$OUT/<n>.json`: `started_at`, `last_head`, `initial_review` (`done` or `skipped`), `flake_reruns` (item keys already rerun once), `cancel_reruns` (a count per cancelled check and SHA) and `attempts` (a count per item, such as `check:e2e`, `conflict` or `thread:<id>`). A resumed run keeps its `started_at`, so the time cap counts from the first pass.

## Repo config

Read these keys from `.agentic-workflow/repo.json` through the reader `$SHARED_DIR/repo-config.sh get repo <key>` when it exists, else with `jq` on the file. The Step 3 block shows the read for `reviewBots`.

- `reviewBots`: the review bot logins whose review must cover the head commit (Gate 2). Without it, every login ending in `[bot]` that left a review on this PR counts.
- `skipReviewLoop`: PR kinds that skip Step 1. The kind is the PR title's conventional-commit type (`docs`, `chore`, `fix`). Without it, every PR runs Step 1.
- `prLabels`: labels Step 2 adds to every PR. `prLabelsWhenUi`: labels it adds when the diff touches UI files (a preview deploy label, for example).

A reader exit of 3 or 4 (no file, no key) means the key is not set. Exit 5 (schema-invalid): use the defaults and say so in the report.

## Step 1: Review once

Skip this step for `--skip-initial-review`, for a PR kind in `skipReviewLoop`, or when the state file says `done`.

1. **Spawn a subagent** (tier: default) that runs **Invoke skill `review`** on the PR. It answers with the path `$AW_DIR/reviews/<n>.json` and the count per severity.
2. Blocking findings: **Spawn a subagent** (tier: default) that runs **Invoke skill `addressReview`** on the PR. It answers in the `thin-orchestrator.md` shape.
3. Run `/review` a second time only when a fix changed behavior: non-test source beyond a rename or a wording change. Never run it a third time.
4. A blocking finding still open after the second run: stop and report it as a blocker.

Suggestions and nits get a fix or a written answer on their thread. They never start another review run. Write `initial_review: done` in the state file. A caller's own rules wrap this step: specToProvenPR re-runs its proof after review fixes.

## Step 2: Ready and labels

Run this before the watch. A required check that waits for a label (a preview deploy, for example) starts only once the label is on the PR.

1. **Draft.** With `--ready`, run `gh pr ready <n>`. Without it, a person's run asks once (**Ask the user**: mark it ready, or keep it a draft and watch). A caller's run without `--ready` keeps the draft.
2. **Labels.** Add the `--label` values and `prLabels` with `gh pr edit <n> --add-label <csv>`. Add `prLabelsWhenUi` when `git -C "$WT" diff --name-only origin/<base>...HEAD` lists a UI file (component, page, route, template or stylesheet).
3. A label that does not exist on the repo: say so in the report and go on. Never create a label.

## Step 3: One pass over the four HEAD gates

One pass reads everything fresh and writes every answer to a file under `$OUT`. Print only the gate lines.

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"; source "$SHARED_DIR/repo-slug.sh"; OUT="$AW_DIR/pr-champion"
OWNER_NAME="$(gh repo view --json nameWithOwner -q .nameWithOwner)"
LOCAL_HEAD="$(git -C "$WT" rev-parse HEAD)"
gh pr view "$PR" --json state,isDraft,headRefOid,mergeable,mergeStateStatus,url > "$OUT/$PR-view.json"
HEAD="$(jq -r .headRefOid "$OUT/$PR-view.json")"
RC="$SHARED_DIR/repo-config.sh"
if [ -x "$RC" ]; then BOTS="$("$RC" get repo reviewBots 2>/dev/null)"; else BOTS="$(jq -c '.reviewBots // empty' "$WT/.agentic-workflow/repo.json" 2>/dev/null)"; fi
gh pr checks "$PR" --json name,state,bucket,link,workflow > "$OUT/$PR-checks.json"   # exit 8 means a check is pending; the JSON is still written
gh pr checks "$PR" --required --json name,bucket > "$OUT/$PR-required.json" 2>/dev/null || echo '[]' > "$OUT/$PR-required.json"
gh api "repos/$OWNER_NAME/pulls/$PR/reviews" --paginate --jq '.[] | {login: .user.login, state, commit_id}' | jq -s . > "$OUT/$PR-reviews.json"
bash "$SHARED_DIR/scripts/review-threads.sh" "$OWNER_NAME" "$PR" > "$OUT/$PR-threads.json" || rm -f "$OUT/$PR-threads.json"   # every page; a failed read leaves no file
bash "$SHARED_DIR/scripts/readiness-observe.sh" "$(jq -r .url "$OUT/$PR-view.json")" "$OUT/$PR-readiness.json" > "$OUT/$PR-readiness.txt"   # observe only
```

First check the head. `HEAD` is `headRefOid` from the view. Every gate holds only when `LOCAL_HEAD` equals `HEAD`.

- Local is behind (someone else pushed): `git -C "$WT" pull --ff-only` when the tree is clean (under Sindri / `AW_SANDBOX=1`: `git -C "$WT" fetch --no-tags --refmap="" origin "<headRefName>" && git -C "$WT" merge --ff-only FETCH_HEAD`), then run the pass again.
- Local is ahead (a fix is not pushed yet): push it (under Sindri / `AW_SANDBOX=1`: `git -C "$WT" push origin "HEAD:refs/heads/${AW_SINDRI_PR_BRANCH:-<headRefName>}"`), then run the pass again.
- The two diverged: stop as a blocker. Never force-push.

Then the four gates, all on `HEAD`:

1. **Checks done and green.** Every check sits in the `pass` or `skipping` bucket; none is `pending`, `fail` or `cancel`. Every required check is in the list. Zero checks is never green when CI exists for the repo: `.github/workflows/`, `.buildkite/` or a required check, or a check seen on an earlier pass. Zero checks counts as pending. A check whose name has `(skipped: draft)` is not green. When CI gives no verdict, the [local gate](#when-ci-has-no-verdict) can hold this gate.
2. **Review bots fresh on HEAD.** For each bot in the list, its latest review that is not `PENDING` has `commit_id` equal to `HEAD` and a state other than `CHANGES_REQUESTED`. A bot that reviewed an older commit and is silent on `HEAD` has not passed. Silence is not clean.
3. **No open threads.** Zero review threads with `isResolved == false` in `$OUT/$PR-threads.json`, from people and bots alike. The file holds every page, past the first 100. No file means the read failed: this gate fails the pass.
4. **No conflict.** `mergeable` is `MERGEABLE`. `UNKNOWN` means GitHub is still computing: read it again after 10 seconds, up to 3 times. Still `UNKNOWN` fails this pass.

These `jq` lines print the check gate and the bot gate:

```bash
[ -n "$BOTS" ] || BOTS="$(jq -c '[.[].login | select(endswith("[bot]"))] | unique' "$OUT/$PR-reviews.json")"
jq -r '"checks: \(length) total, \(map(select(.bucket=="pass" or .bucket=="skipping"))|length) green, \(map(select(.bucket=="pending"))|length) pending (\(map(select(.bucket=="pending").name)|join(", "))), \(map(select(.bucket=="fail"))|length) red (\(map(select(.bucket=="fail").name)|join(", "))), \(map(select(.bucket=="cancel"))|length) cancelled (\(map(select(.bucket=="cancel").name)|join(", ")))"' "$OUT/$PR-checks.json"
jq -r --arg head "$HEAD" --argjson bots "$BOTS" '$bots[] as $b | ([.[] | select(.login==$b and .state!="PENDING")] | last) as $r
  | if $r == null then "bot \($b): no review yet"
    elif $r.commit_id != $head then "bot \($b): stale, last review on \($r.commit_id[0:7]), head is \($head[0:7])"
    elif $r.state == "CHANGES_REQUESTED" then "bot \($b): changes requested on head"
    else "bot \($b): \($r.state) on head" end' "$OUT/$PR-reviews.json"
```

Write the five lines (head match, checks, bots, threads, mergeable) to `$OUT/<n>-gates.txt`, then the line in `$OUT/<n>-readiness.txt`, and set `last_head` in the state file. A merged or closed `state` ends the run here.

The readiness line is Sindri's decision (`readiness (observe): held at <sha>: <codes>`, `ready at <sha>` or `unavailable (...)`). It is observe only. It never changes a gate, Step 2's ready step or the report's verdict. Acting on it waits for the project proof reader and a pilot (issue 5222).

## When CI has no verdict

CI can sit queued for hours, never start, or be refused for quota. Don't report `waiting-on-ci` forever. Run the repo's own gate on the head, when nothing that ran is red and either holds:

- **Waited.** Checks are pending, absent or skipped for a draft, and `--ci-wait` minutes have passed since the first pass that saw this head. Keep that time in the state file as `ci_waiting[<sha>]`.
- **Refused.** Every red check is a job GitHub did not start. Its annotations say so: `gh api repos/{owner}/{repo}/check-runs/<id>/annotations` has "The job was not started because". No wait is needed, and no fixer starts for these checks.

A check that ran and failed goes to Step 4 as before. A cancelled check is rerun first, as Step 4 says.

**Run the gate on `HEAD` merged with the base**, in `WT`, with the tree clean. A head that passes alone can fail on the base it will land on. Use the first that fits:

1. An `aw-meta` team owns this repo (`aw-meta status` names it) and the PR's base is `main`: `aw-meta gate-run <n>`, with `--local` when its `gate.mode` is `ci`. It merges the head onto `origin/main` itself. It needs `gate.localFallback` in `ci` mode; without it, use the next item. Never edit the team file.
2. The commands the repo's `AGENTS.md` lists for its merge gate (else its build, lint and test commands), for the parts the diff touches. Follow that file's limits on heavy jobs. First fetch the PR's base branch, note its sha as `<base>`, and run `git merge --no-commit --no-ff <base>`. A conflict goes the way any merge conflict of this PR goes. After the run, `git merge --abort` (nothing to abort when `HEAD` already holds `<base>`). Never commit or push that merge.
3. Neither exists: stop as a blocker ("CI gave no verdict on `<sha>` and the repo has no local gate").

**Spawn a subagent** (tier: default) for the run. It writes the full output to `$AW_DIR/pr-champion/<n>-local-gate.log` and answers with each command, its exit code and its test counts.

A test that fails here is checked alone on the base branch. When it fails there the same way, name it in the report and don't count it (under `aw-meta`, `gate-rerun` records this). Any other failure is a red check: Step 4 fixes it.

With the local gate passing, gate 1 holds. Write `checks: local gate passed at head <sha> on base <base sha>; CI: <pending, refused or absent>` in the gates file, and say the same in the report. A push or a moved base makes the local run stale. CI that finishes before the report decides again: its red is red.

Skip this in `readonly`. Under Sindri, a refused check runs the local gate at once, and a pending one stays `waiting-on-ci`, since a Step doesn't wait.

## Step 4: Fix what failed, in subagents

Each failure gets its own fixer. Fixers push to the same branch, so run them one at a time: conflicts first, then threads, then red checks. Thread fixes land before CI is touched, so one push restarts CI once. After a fixer pushes, go straight back to Step 3; a push restarts every check.

A pending check or a bot that has not reviewed yet is not a failure. Do nothing for it and go to Step 5.

**A cancelled check is not a red check.** Nothing ran to the end, for example because no runner was free. Start no fixer for it. Run it again, then treat it as pending:

1. GitHub Actions: `gh run rerun <run-id> --failed`. When that refuses, `gh run rerun <run-id>`. Buildkite: retry the job.
2. Count it in `cancel_reruns` in the state file, keyed `check:<name>@<sha>`.
3. A check cancelled a third time on the same SHA is a blocker: report "cancelled 3 times on `<sha>`" with the run link.

`gh run rerun` waits for nothing: when the run has other jobs still going, it refuses, so leave the check for the next pass.

Every fixer brief has these lines, and asks for the `thin-orchestrator.md` answer shape:

```text
Goal: <one failure, by name>
Worktree: <WT>, branch <head>, PR <n>
Acceptance criteria: the cause is fixed in source; the check is never skipped, loosened, retried or deleted; one commit pushed; no force push, no rebase
Proof command: <the local command that runs the failing step>
Answer: verdict, artifact path, up to 5 lines
```

**A red check, flake or real?** Before a red check counts as an attempt, **Spawn a subagent** (tier: fast) that classifies it from the log and the history. It calls the check a flake only when both hold:

- The failing test or step is outside the code this PR changes (no changed file or its tests names it), and
- the base branch shows it unstable: it both passed and failed in runs of the last 5 base commits, or the single rerun below passes.

A check the PR could have broken is real, even if it passed on base. Never call a check a flake because it passed on base alone.

The classifier does not rerun anything. For a flake, you run `gh run rerun <run-id> --failed` once per check per head SHA and count it in `flake_reruns` in the state file (the item key, such as `check:e2e@<sha>`). The rerun is the single retry: if the check is red again on the same SHA, it is real and Step 4 fixes it. A rerun that passes is recorded as `flake` with its run link in the report and adds nothing to `attempts`.

**A red check.** Read the provider from the check's `link`, then **Spawn a subagent** (tier: default; `lean-coder` where installed). Its brief names the log file `$AW_DIR/pr-champion/<n>-ci-<check-slug>.log` and how to fill it:

- **GitHub Actions** (`github.com/<owner>/<repo>/actions/runs/<run-id>`): `gh run view <run-id> --log-failed > <log file>`.
- **Buildkite** (`buildkite.com/<org>/<pipeline>/builds/<number>`, maybe with `#<job-id>`), first that works:
  1. A Buildkite MCP server, when the host has one: its failed-job-log tool, or its build tool and then each failed job's log.
  2. The `bk` CLI, when it is on PATH. Its log command differs by version, so read `bk job --help` first.
  3. The REST API, when the environment has `BUILDKITE_API_TOKEN`. `curl -fsS -H "Authorization: Bearer $BUILDKITE_API_TOKEN" https://api.buildkite.com/v2/organizations/<org>/pipelines/<pipeline>/builds/<number>` lists the jobs. For each job with `state` `failed`, `.../builds/<number>/jobs/<job-id>/log` returns JSON whose `content` is the log.
  4. None of these: stop as a blocker. Name the link and say which reader is missing. Never guess the cause from the check's name.
- **Any other CI**: the fixer opens the link with the web fetch tool when it is public. Otherwise stop as a blocker with the link.

The fixer writes the log to the file and reads only the failing lines. It finds the cause, fixes it, runs the proof command and pushes.

**Open threads.** **Spawn a subagent** (tier: default) that runs **Invoke skill `addressReview`** on the PR. That skill reads the GitHub threads, fixes or answers each one, replies and resolves. Never fix threads with inline GraphQL here.

**A conflict.** **Spawn a subagent** (tier: default; `lean-coder` where installed). Brief: `git fetch origin <base>`, then `git merge origin/<base>` in `WT` (under Sindri / `AW_SANDBOX=1`: `git -C "$WT" fetch --no-tags --refmap="" origin <base>` then `git -C "$WT" merge FETCH_HEAD`). Resolve each conflict, run the tests the merged files touch, commit the merge and push (under Sindri / `AW_SANDBOX=1`: `git -C "$WT" push origin "HEAD:refs/heads/${AW_SINDRI_PR_BRANCH:-<headRefName>}"`). No rebase, no force push.

**Attempts.** Add one to the item's count in the state file before each fixer. An item that fails again after 2 fixes is a blocker. A fixer that answers `blocked`, or a finding that needs a product or scope call, is a blocker too.

## Step 5: Wait, then pass again

Use the **Wait, then run again** capability (`capabilities.md`), every `--interval` seconds, until the time cap. When the wait is a shell command, use the read-only watcher. It returns early when the PR merges or closes, and a watcher run in the background can wake Step 3 before the interval ends:

```bash
aw-pr-watch --repo "$OWNER_NAME" --pr "$PR" --interval 60 --deadline "${INTERVAL}s" --json > "$OUT/$PR-watch.jsonl"
```

Give that shell call a timeout above the interval. When the host can run the watcher in the background (a Monitor-style capability), start it that way and run Step 3 on the first `change` line that is a check reaching a final state, a new thread or review, or a new head commit. Ignore a check moving from pending to running. Without a background watcher, this call blocks until the watcher exits. Exit 4 means the interval passed with the PR still open: run Step 3. Exit 0 means it merged or closed (the last line says which): report that. On exit 3 (another watcher holds the PR), 5 (reads failed) or a missing `aw-pr-watch`, run `sleep "$INTERVAL"` instead.

**Don't ask the user early.** While a check is pending, a fixer is running or a bot has not reviewed `HEAD`, say nothing and wait. The run speaks to the person only in Step 6.

## Step 6: Report

Stop only for one of these:

| Stop | Report |
|------|--------|
| all four gates hold on one pass | `merge-ready at <sha>` |
| the PR is a draft without `--ready`, and gates 1, 3 and 4 hold | `held as draft at <sha>` with the reason |
| merged or closed by someone else | the final state and who did it |
| a blocker (Step 4, a diverged head, no verdict and no local gate, an unreadable log) | what is open, what the fixers tried, the decision needed |
| the time cap | everything still open, the last head sha |
| `readonly` or a Sindri Step | the one pass, below |

Read the sha from git at report time, never from memory: `git -C "$WT" rev-parse HEAD`. It must equal `headRefOid`.

The `merge-ready` report has the PR link, `merge-ready at <full sha>` and the check counts (`14 green, 0 pending, 0 red`). When the local gate stood in, its first lines say **"proof is local, not CI"**, with what CI showed, each command run, its test counts and any test that also fails on base. A branch protection rule that requires checks still stops the merge: say so when `--required` lists any. It also lists each bot with the sha it reviewed, the threads resolved during the run and the fixes pushed. It ends with the readiness line as it reads (observe only). Then stop for the human merge. A push after the report makes it stale: run Step 3 first.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Run Step 1's review, one Step 3 pass and the Step 4 file edits in the working tree. Skip `gh pr ready`, labels, thread replies, resolves and the Step 5 wait. Print each git or gh command you would have run under a `Would run:` heading.

## Under Sindri

When the environment has `AW_RESULT_SKILL` (a Sindri Step, for this skill or for a caller), run Steps 0 to 2, one Step 3 pass, and **one Step 4 fix pass** for any failing gate (conflicts, open threads, already-red checks, or a rerun of cancelled checks; commit and push fixes, or edit PR metadata for PR-description checks), then one fresh Step 3 check of `HEAD`. Skip only **Step 5**: a Step must not wait for hours, and Sindri's `pr_wait` workflow block owns the durable watch. Report `merge-ready at <sha>` only when all four gates hold on that final Step 3 pass; otherwise report `waiting-on-ci` (after pushing fixes, after rerunning a cancelled check, or when checks/bots are still pending) or `blocked` (if a fixer hit a blocker or needs a human decision). Put "watch skipped: running as a Sindri Step" in the summary. A question goes in `waiting` (a non-empty string), never **Ask the user**.

Under Sindri (`AW_SINDRI_WORKTREE` or `AW_SANDBOX=1`):
- **Stay in `$AW_SINDRI_WORKTREE`.** Never `cd` into another worktree from `git worktree list` and never create a worktree; Sindri starts `$AW_SINDRI_WORKTREE` at the PR head commit on `$AW_SINDRI_BRANCH`.
- **Fetch without touching `refs/remotes`.** Use `git -C "$WT" fetch --no-tags --refmap="" origin <branch>` whenever syncing `<headRefName>` or `<base>`, because `refs/remotes` is read-only inside the sandbox.
- **Push to the PR's head branch explicitly.** Push every commit with `git -C "$WT" push origin "HEAD:refs/heads/${AW_SINDRI_PR_BRANCH:-<headRefName>}"` (and pass that exact command in every Step 4 fixer brief). Never run bare `git push`, which would push to the local run branch instead of the PR branch.

## Next steps

- `/landAndDeploy --wait` — after `merge-ready`, waits for the human merge, then deploys
- `/addressReview` — when the person wants to answer new comments by hand after the report
- `/rootCause` — when a check fails for a reason the fixer could not prove

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/prChampion-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes. Then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. Under `AW_RESULT_SKILL`, write the same JSON to `AW_RESULT_FILE` too, with a question in `waiting`.

```aw-result
{
  "skill": "prChampion",
  "artifacts": ["/home/me/.agentic-workflow/acme-tally/pr-champion/12.json", "/home/me/.agentic-workflow/acme-tally/pr-champion/12-gates.txt"],
  "summary": "PR 12 not merge-ready: check e2e pending, acme-review[bot] last reviewed 3f1c2aa, not head 9b0d41e",
  "pr": 12,
  "pr_url": "https://github.com/acme/tally/pull/12",
  "verdict": "waiting-on-ci",
  "head_sha": "9b0d41e5c2f0a7d4b1e3c6a8f9d2b4e6a1c3e5f7",
  "gates": {"checks": "6 green, 1 pending (e2e), 0 red", "bots": "acme-review[bot]: stale", "threads": "0 open", "mergeable": "MERGEABLE"}
}
```

Keys: `skill` (`prChampion`), `artifacts` (absolute paths of `pr-champion/<n>.json` and `pr-champion/<n>-gates.txt`), `summary` (one line).
Plus `pr` (PR number), `pr_url` (PR URL) and `verdict` (`merge-ready | held-as-draft | merged | closed | blocked | timeout | waiting-on-ci`).
`waiting-on-ci` is a `readonly` or Sindri pass that ended with a gate still open.
Then `head_sha` (the full head sha of the last pass) and `gates` (one line each for `checks`, `bots`, `threads`, `mergeable`).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
