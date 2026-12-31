---
name: deslop
description: "Remove AI-generated slop, dead code, redundant checks, and hygiene regressions from a branch or PR diff using the polyglot repo-hygiene rubric, then verify tests pass."
argument-hint: "[pr-number-or-url | --base <ref>]"
allowed-tools: Bash(git *), Bash(gh *), Bash(bash *), Bash(source *), Read, Edit, Write, Glob, Grep, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Deslop — Branch & PR Hygiene Cleanup

Prunes AI-generated slop and repository hygiene regressions on a branch or PR diff without changing intended product behavior. Uses `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-hygiene.md` as the single-source rubric.

Every run ends with the [Result block](#result-block), whatever the outcome: done, no change, stopped, failed, or a question back to the user. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: apply behavior-preserving cleanup edits, run the repo's verification checks, commit, and push when invoked on a PR branch (or under Sindri `pushes: true`).
- `readonly`: analyze the diff and list concrete cleanup edits without modifying files, committing, or pushing; print any git/gh write command under `Would run:`.

## Under Sindri (`AW_RESULT_SKILL=deslop`)

When the Result block's gate printed `AW_RESULT_SKILL=deslop`:
- Stay in `$AW_SINDRI_WORKTREE` (never run `gh pr checkout` or `cd` into sibling worktrees). Target the PR named by the `pr` input (already checked out on `$AW_SINDRI_BRANCH`, or resolve via `git rev-parse HEAD`).
- If edits pass tests, commit cleanly (`chore(deslop): remove branch slop and hygiene issues`) and push explicitly with `git push origin "HEAD:refs/heads/${AW_SINDRI_PR_BRANCH:-<headRefName>}"` (or `HEAD:refs/heads/$AW_SINDRI_BRANCH` if neither is known); set `status` to `"done"`. Never emit `status: "done"` if `git push` fails — report the push failure in `"waiting"`.
- If the diff is already clean (zero actionable slop), make no commit and push nothing; set `status` to `"no_change"`.
- Any ambiguity or blocker goes in `"waiting"` (non-empty string), never `AskUserQuestion`.

## Step 1: Load Rubric & Inspect Diff Scope

Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-hygiene.md`.

Resolve the diff range (`--base <ref>`, the PR's base branch via `gh pr view <pr> --json baseRefName`, or `origin/HEAD` / `main`):

```bash
ORIGIN_HEAD="$(git symbolic-ref refs/remotes/origin/HEAD 2>/dev/null || true)"
BASE="${BASE_REF:-${ORIGIN_HEAD:+${ORIGIN_HEAD#refs/remotes/}}}"
BASE="${BASE:-main}"
git diff --stat "$BASE...HEAD"
git diff "$BASE...HEAD" --name-only
```

Restrict cleanup strictly to files changed in this diff (plus any dead newly added files). Never perform unrelated repo-wide formatting sweeps.

## Step 2: Audit Changed Files Against `repo-hygiene.md`

For every changed source file, check the polyglot checklist in `_shared/repo-hygiene.md`:
1. **Dead code & clutter:** unused imports/variables/helpers, commented-out code, stray `console.log`/print debugging, narrating comments that restate code.
2. **Redundant defensive checks:** unnecessary null checks, redundant `?.`/`??`, or type casts already guaranteed by types/callers.
3. **Speculative abstractions:** single-caller forwarding wrappers or duplicate helpers that repeat an existing repo module.
4. **Silent error swallowing:** empty `catch` blocks, ignored errors, or broad fallback defaults hiding real failures.
5. **Diff discipline:** accidental unrelated edits or leftover temporary files.

If zero actionable items are found, stop cleanly with `status: "no_change"` and report that the diff is clean.

## Step 3: Apply Behavior-Preserving Edits & Verify

1. Check `git status --porcelain` first; if the tree already has uncommitted edits, stop and ask the user (or emit `"waiting"` under `AW_RESULT_SKILL=deslop`) rather than reverting or committing unrelated changes.
2. Apply only clear, behavior-preserving cleanups. Do not alter public contracts or remove intentional guards/tests.
3. Run the repo's relevant build, lint, and test commands (check `.agentic-workflow/commands.json` or `AGENTS.md`; use `scripts/heavy.sh` where required).
4. If any test or build fails, revert the offending edit or fix it until all checks pass — never commit a broken build.
5. Review `git diff` to confirm every edit is concise, accurate, and scoped to the diff.
6. Under `AW_GIT_MODE=full`: stage, commit, and push if running on a PR branch (unless the user asked not to push). If `git push` fails, report the error and stop (under `AW_RESULT_SKILL=deslop`, put the failure in `"waiting"`) — never report `status: "done"`.

## Next steps

- `/review`: run a full multi-lens PR review on the cleaned diff
- `/shipRelease`: push and open or update the PR once checks pass

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file (Write tool) first; then open your final reply (after the last tool call) with the same JSON as a fenced `aw-result` block before any prose or `## Next steps`. File path: `$AW_DIR/results/deslop-<timestamp>.json`, or `AW_RESULT_FILE` when `AW_RESULT_SKILL=deslop` (questions go in `"waiting"`, never `AskUserQuestion`). See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`deslop`), `status` (`done` when edits were committed/applied, `no_change` when diff was already clean), `edits` (count of cleaned files as text, e.g. `"3"` or `"0"`), `artifacts` (absolute paths of modified files or `[]`), `summary` (one line).

```aw-result
{
  "skill": "deslop",
  "status": "done",
  "edits": "2",
  "artifacts": ["/home/u/repo/src/orders.ts"],
  "summary": "Removed 2 unused helpers and 1 redundant null check; unit tests pass."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
