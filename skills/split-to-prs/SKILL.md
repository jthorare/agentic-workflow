---
name: split-to-prs
description: "Use when one branch holds too much for a single review and you want it cut into a stack of smaller pull requests, lowest layer first (schema or core, then service, then API or UI, then docs). Builds new stacked branches from the base, checks each compiles and passes tests alone, and opens each PR on the one below. Leaves the source branch untouched. Not for polishing code (simplify)."
argument-hint: "[<branch>] [--base <ref>] [--plan-only]"
allowed-tools: Agent, Read, Write, Glob, Grep, Bash(git *), Bash(gh *), Bash(bash *), Bash(SHARED_DIR=*), Bash(source *)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# split-to-prs

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Takes a finished branch and turns its diff into a stack of PRs a person can review in one sitting each. Each PR holds one layer. PR 1 targets the base branch, PR 2 targets PR 1's branch, and so on. The source branch is never rewritten, so open review comments on it stay valid.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything below.
- `readonly`: do steps 1 to 3 (read the diff, write the plan). Make no branch, worktree, commit, push, PR or PR comment, and change no remote ref. Print each git or gh command steps 4 and 5 would run under a `Would run:` heading, and set `verdict` to `planned`.

`--plan-only` behaves like `readonly` for this run. So does a Sindri Step (`AW_RESULT_SKILL=split-to-prs`): its sandbox allows no new worktree and writes only its own branch, so the skill writes the plan, reports `verdict: planned` and stops. The plan's file `plan.md` is the Step's output; a person or a later step opens the stack.

## Steps

### 1. Read the branch

```bash
SRC="${1:-$(git branch --show-current)}"
BASE="${BASE_ARG:-$(git symbolic-ref -q --short refs/remotes/origin/HEAD || echo origin/main)}"
git rev-parse -q --verify "$BASE" >/dev/null || BASE=main
BASE_BRANCH="${BASE#origin/}"   # gh and git push want the branch name, not origin/<name>
MB="$(git merge-base "$BASE" "$SRC")"
git diff --stat "$MB" "$SRC"
git log --oneline "$MB..$SRC"
```

Stop with `verdict: not-needed` when the diff is at most 400 changed lines in at most 10 files: one PR is fine. Stop with `blocked` when `$SRC` has uncommitted work you cannot see in the diff, or when the base is missing.

### 2. Group the files into layers

Put each changed file in one layer, lowest first. A layer may only depend on the layers below it.

1. **Foundation:** schema, migrations, config, shared types, core domain code.
2. **Logic:** services, jobs, adapters that use the foundation.
3. **Surface:** HTTP routes, CLI commands, UI, generated clients.
4. **Docs and wiring:** docs, changelog, feature-flag defaults, CI.

A test file goes with the code it tests. If a file's hunks belong to two layers, split by hunk (`git apply` of a filtered patch). If a layer is still over 400 changed lines, split it by feature folder. Drop a layer that is empty. Aim for 2 to 5 PRs; one more PR is worse than one bigger layer.

Write the plan to `$AW_DIR/split/<branch-slug>/plan.md`: one row per PR with its branch name, files, line count and the one-line reason it stands alone.

### 3. Check that each slice stands alone

A slice must build and pass tests without the slices above it. For each layer, ask: does any file in it import a symbol only a later layer adds? If yes, move that file up, or move the symbol down. Repeat until no layer depends on a later one. Then show the plan with **Ask the user** when more than 3 PRs result: "Open N stacked PRs as planned?" Skip the question under `AW_RESULT_SKILL`; the plan stands.

### 4. Build the branches

For each layer in order, `n` from 1:

1. Branch name: `<source-branch>-stack-<n>-<layer>`.
2. Make a worktree for it. Take the path from `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/sindri-worktree.sh create <branch> <start>` in a Sindri-profiled repo (exit 3 means not profiled; then use `git worktree add -b <branch> "$(bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/worktree-path.sh" <branch>)" <start>`). `<start>` is the merge base `$MB` for slice 1 (so base commits that landed after the fork never show up as differences) and the previous slice's branch after that.
3. Bring in the layer's files from the source: `git checkout <source> -- <files>` for added and changed files, `git rm` for each file `git diff --name-status $MB <source>` marks deleted (a rename is a delete plus an add), and `git apply` of the filtered patch for split files.
4. Commit once: `type: short description` of the layer.
5. Run the build and the narrowest tests that cover the layer (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/test-runner-detection.md`). One heavy job at a time. If it fails because a symbol lives in a later layer, go back to step 3.

After the last slice, the last branch's tree must equal the source branch's tree:

```bash
git diff --stat "<last-stack-branch>" "$SRC"   # must print nothing
```

A difference means a file was lost between layers. Fix the plan, never the source branch.

### 5. Open the stack

Push each branch (`git push -u origin <branch>`), then open its PR on the branch below it:

```bash
gh pr create --base "<previous-branch or $BASE_BRANCH>" --head "<branch>" --title "<type: layer summary> (n/N)" --body-file "<body>"
```

Each body follows `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/pr-body.md` and adds one line: "Part n of N. Depends on #<previous PR>. Source branch: `<branch>`." Open the PRs in order so each one can name the one below it. When a host has a stack tool (`gh stack`), use it for the base chain instead of hand-set bases.

Do not touch the source branch or its PR. Say in the report that it can be closed once the stack merges.

## Report

```
split-to-prs: <verdict>
Source: <branch> (<files> files, <lines> lines) against <base>
Stack:
  1. #<pr> <branch> - <layer>, <files> files, tests <pass|n/a>
  2. #<pr> <branch> - <layer> ...
Tree check: last slice equals source | differs: <files>
```

## Rules

- Never rewrite, force-push or delete the source branch.
- Never open a PR whose slice fails its own build.
- Merge order is bottom up. Say so in the report; this skill merges nothing.

## Next steps

- `/prChampion` on PR 1: get it merge-ready first.
- `/attach-diagram-to-pr`: put the stack diagram on PR 1.
- `/review` on each slice, lowest first.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/split-to-prs-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=split-to-prs`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`split-to-prs`), `artifacts` (absolute paths: the plan file), `summary` (one line), plus `verdict` (`done` when the stack is open and the tree check passed, `planned` when git mode, `--plan-only` or a Sindri Step stopped before any branch, `not-needed` when one PR is fine, `blocked` otherwise); `prs` (the PR numbers in stack order, comma-separated, empty when none); `slices` (how many PRs the plan has).

```aw-result
{
  "skill": "split-to-prs",
  "verdict": "done",
  "prs": "412,413,414",
  "slices": 3,
  "artifacts": ["/home/u/.agentic-workflow/acme-api/split/feat-billing/plan.md"],
  "summary": "Opened 3 stacked PRs (#412 to #414); last slice equals the source tree."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
