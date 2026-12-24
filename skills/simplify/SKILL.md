---
name: simplify
description: "Use when code you changed needs tidying before review: copy-pasted helpers, needless branches, slow loops or a wordy Markdown doc. Reviews the branch diff for reuse, clarity and efficiency, applies behavior-preserving edits and re-runs the tests. `--prose` fixes Vale hits with check-prose.sh. Not for hunting bugs (review) or cutting a branch into PRs (split-to-prs)."
argument-hint: "[paths...] [--base <ref>] [--all] [--prose | --mode code|prose] [--strict]"
allowed-tools: Agent, Read, Edit, Write, Glob, Grep, Bash(git *), Bash(bash *), Bash(SHARED_DIR=*), Bash(source *)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# simplify

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Cleans up the code a branch changed, and nothing else. It looks for three things, applies the small edits that keep behavior the same, and proves the tests still pass. `--prose` does the same job for Markdown: it fixes the hits that `scripts/check-prose.sh` reports.

**Name.** A host may ship its own `/simplify` command (Claude Code does). The two share no files, so both stay installed. This skill differs in four ways: it stays inside the branch diff unless you pass `--all`, it re-runs the repo's tests after the edits, it has `--prose`, and it ends with the Result block. A workflow that needs those names this skill in a Skill call (**Invoke skill `simplify`**), not the slash command. Which one a bare `/simplify` runs depends on the host.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full` and `readonly`: the same. The skill edits files in the working tree and runs read-only git commands. It makes no branch, worktree, commit, push or PR in either mode. You commit the result.

## Arguments

| Argument | Meaning |
|---|---|
| `paths...` | Limit the work to these files or folders. Default: every file the branch changed. |
| `--base <ref>` | Diff against this ref. Default: `origin/HEAD`, else `main`, else `master`. |
| `--all` | Allow edits in the named `paths` even where the branch did not change them. Needs at least one path. |
| `--prose` | Markdown mode. Skips the code lenses. `--mode prose` means the same, and `--mode code` is the default (a Sindri block passes `--mode`). |
| `--strict` | With `--prose`: warnings fail too, as in `check-prose.sh --strict`. Default: errors only. |

## Steps (code mode)

### 1. Find the scope

Both modes start here. Set the base once:

```bash
BASE="${BASE_ARG:-$(git symbolic-ref -q --short refs/remotes/origin/HEAD || echo origin/main)}"
git rev-parse -q --verify "$BASE" >/dev/null || BASE=main
git rev-parse -q --verify "$BASE" >/dev/null || BASE=master
MB="$(git merge-base "$BASE" HEAD)"
{ git diff --name-only --diff-filter=ACMR "$MB"; git ls-files --others --exclude-standard; } | sort -u
```

Drop lockfiles, snapshots, generated files and tests that only pin behavior. With `paths...`, keep the files under them. If the list is empty, stop: `verdict: done`, summary "nothing changed on this branch".

Under Sindri (`AW_RESULT_SKILL=simplify`), the diff is the one in the launch's checkout. Make no network call and no `gh` call.

### 2. Run three lenses

**Dispatch in parallel** (tier: fast) three subagents, one per lens. Each reads the diff itself (`git diff <merge-base> -- <files>`) and the code around it, and writes its findings to `$AW_DIR/simplify/<lens>.json`. Give each only the file list, the merge base and its lens. Each returns its path and a count.

| Lens | Looks for |
|---|---|
| reuse | New code that repeats a helper, constant or type the repo already has. Search the repo before you call something new. Two copies of one block in the diff. |
| clarity | Dead branches, flags nobody sets, nesting that an early return removes, names that say nothing, comments that restate the line, abstractions with one caller. |
| efficiency | Work done in a loop that can happen once, repeated reads of the same data, N+1 calls, needless copies or allocations on a hot path. |

A finding has `path`, `line`, `what` (one sentence), `edit` (the smallest change) and `risk` (`none` or why behavior might move). A finding with real risk is not an edit: list it in the report and leave the code alone.

### 3. Apply the edits

Apply only findings with `risk: none`. Take them file by file.

1. Keep each edit local. No rename that crosses the diff's files, no signature change, no moved file.
2. Stay inside the scope from step 1. A fix outside it goes in the report as a suggestion.
3. When two findings touch the same lines, apply the clearer one and skip the other.

### 4. Prove the tests still pass

Find the test command with `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/test-runner-detection.md`, or from `AGENTS.md` and `.agentic-workflow/commands.json`. Run the narrowest run that covers the changed files, in the foreground, one heavy job at a time.

- Green: done.
- Red: undo the edits of the last batch, one file at a time, by applying each inverse edit, until the run is green. Say which edits you dropped.
- No test command found: say so, set `tests` to `none`, and keep only edits whose diff you can read as equal.

## Steps (`--prose`)

1. Set `BASE` as in code mode step 1, then run the checker from the repo's own checkout:

   ```bash
   ROOT="$(git rev-parse --show-toplevel)"
   [ -x "$ROOT/scripts/check-prose.sh" ] || { echo "no scripts/check-prose.sh in this repo"; exit 3; }
   bash "$ROOT/scripts/check-prose.sh" --base "$BASE" ${STRICT:+--strict} ${PATHS[@]+"${PATHS[@]}"}
   ```

   It prints `file:line:col: error|warning Rule: message`. Exit 0 means no errors (and no warnings under `--strict`).
2. Fix each hit at its line. Keep the meaning, cut the filler, split long sentences, use the active voice. Touch only the lines the hit names.
3. Run the checker again. Repeat up to 5 rounds. Stop when it exits 0.
4. A hit you cannot fix without changing the meaning stays in the report with its rule name.

When the repo has no `scripts/check-prose.sh`, the checker is not there to run: `verdict: blocked`, summary "no prose checker in this repo", and no edit. Do not claim a clean run.

Errors only is the default, as in `check-prose.sh`. Warnings (sentence length, paragraph length, passive voice, noun stacks) show in the output. Fix them too when you can; `--strict` makes them required.

## Report

```
simplify: <verdict>
Scope: <N files>, base <ref>
Applied: <count> edits (reuse <a>, clarity <b>, efficiency <c>)
Left alone: <count> findings with risk (each: path:line, why)
Tests: <command> passed | none found | failed, edits dropped: <list>
```

## Rules

- Behavior stays the same. If an edit needs a new test to be safe, it is not a simplification.
- Never reformat a file you did not change. A style fix that touches 200 untouched lines is a different PR.
- Never edit tests to make them pass.

## Next steps

- `/review`: look for real bugs now the diff is smaller.
- `/split-to-prs`: if the branch is still too big to review.
- `/shipRelease`: when the branch is ready to open as a PR.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/simplify-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=simplify`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`simplify`), `artifacts` (absolute paths of the lens files the run wrote; `[]` when none), `summary` (one line), plus `verdict` (`done` when the run finished its job, even with nothing to change; `blocked` when it could not check its work, such as no prose checker or tests it could not run); `mode` (`code` or `prose`); `edits` (number of edits applied); `tests` (the command that passed, `none`, or `failed`).

```aw-result
{
  "skill": "simplify",
  "verdict": "done",
  "mode": "code",
  "edits": 4,
  "tests": "npm test -- src/orders",
  "artifacts": ["/home/u/.agentic-workflow/acme-api/simplify/reuse.json"],
  "summary": "4 edits in 3 files, tests green; 1 risky finding left for review."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
