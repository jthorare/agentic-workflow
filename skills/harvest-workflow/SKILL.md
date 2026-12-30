---
name: harvest-workflow
description: "Post-column skill that turns throwaway scripts, repeated CLI commands, or multi-step verification loops from a finished task into reusable Sindri workflows. Deduplicates against existing workflows and commands.json, and exits cleanly when nothing qualifies. Not for tidying diffs (simplify) or scaffolding toolkits (new-toolkit)."
argument-hint: "[--scope <paths>] [--dry-run]"
allowed-tools: Read, Glob, Grep, Write, Bash(git *), Bash(sindri *), Bash(ls *), Bash(source *)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# harvest-workflow

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Chains as a post-column skill after any board column's primary skill (such as `/rootCause`, `/bugFixOrchestrator`, `/review`, or `/prChampion`), or runs standalone after a task ends. It inspects throwaway scripts, repeated shell commands, and multi-step verification loops from the work just completed. When a repeatable pattern is worth keeping, it extracts a clean, parameterized Sindri workflow (or updates an existing one), records what it harvested, and exits cleanly. When nothing qualifies, it exits immediately without creating noise.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full` and `readonly`: the same. This skill runs only read-only git commands and never creates a branch, commit, push, or pull request.

## Arguments

| Argument | Meaning |
|---|---|
| `--scope <paths>` | Additional files or folders to scan for scratch or throwaway scripts alongside the current session and working tree. |
| `--dry-run` | Inspect, deduplicate, and validate candidate workflows without saving them via `workflow_create` or `workflow_replace`. |

## Steps

### 1. Inspect the work just finished

Review the session history, untracked scratch scripts, and any `--scope` paths for repeatable work:

```bash
git status --short
```

Look for candidates in:
- Throwaway scripts written during the session (untracked helper scripts in the working tree or under `$AW_DIR/`).
- Repeated CLI commands run two or more times to check logs, query state, or verify a fix.
- Multi-step verification loops (three or more chained commands or tool calls) that future tasks on this repo or board column will repeat.

Apply a strict reuse bar. A candidate qualifies only when **all three** hold:
1. **Repeatable**: another bug, PR, or release in this repo will need the same sequence.
2. **Parameterizable**: ticket IDs, PR numbers, branches, paths, and hostnames can move into `{{trigger.payload.<field>}}` inputs without breaking the logic.
3. **Self-contained**: the steps map cleanly onto Sindri workflow blocks (`manual`, `command_gate`, `code`, `http`, `prompt`, `run_skill`, `notify`, `condition`).

Skip one-off debugging probes, single standard commands (`git status`, `dotnet test`), and ad-hoc edits tied to one ticket.

**Fast exit:** if no candidate clears the bar, stop here and go straight to Step 5 with `verdict: skipped`, `action: skipped`, `harvested_count: 0`, and `workflows: []`.

### 2. Check existing workflows and `commands.json` for duplicates

Before drafting anything, check what already exists:

1. List stored Sindri workflows with `mcp: sindri/workflow_list` (if the Sindri MCP server is unavailable, run `sindri wf list --json`). If both fail (for example, `sindri serve` is stopped or `sindri` is not on `PATH`), mark Sindri unreachable: continue checking `.agentic-workflow/commands.json` so obvious local duplicates are still caught, but do not treat the run as `done` (even under `--dry-run`) because Sindri deduplication did not run.
2. Read `.agentic-workflow/commands.json` in the repository root if it exists. Check each entry's `id`, `purpose`, and `run.argv`.
3. Check `$AW_DIR/harvest/` for recent harvest records if the folder exists.

Classify each candidate:
- **Duplicate**: any existing Sindri workflow (active or draft/`off`) or `.agentic-workflow/commands.json` entry already covers the same job with nothing missing. Drop it.
- **Update**: an existing Sindri workflow (active or draft/`off`) covers the same domain, and this run found a missing check, parameter, or branch. Read its current graph and revision with `mcp: sindri/workflow_get` (or `sindri wf show <slug> --json`).
- **Create**: genuinely new and reusable. Choose a short kebab-case slug matching `^[a-z0-9][a-z0-9-]{0,62}$` (starts with a lowercase letter or digit, max 63 characters).

If no candidate remains after deduplication and Sindri was reachable, go straight to Step 5 with `verdict: skipped`, `action: skipped`, `harvested_count: 0`, and `workflows: []`.

### 3. Extract, parameterize, and sanitize the workflow

Inspect the live block catalog with `mcp: sindri/workflow_blocks` (or `mcp: sindri/workflow_docs` / `sindri wf blocks`) so every node `type` and `config` field matches Sindri's schema.

Build each workflow spec (`version: 1`, `name`, `description`, `nodes`, `edges`):
- Use a `manual` trigger (`{ "id": "start", "type": "manual", "config": {} }`) unless the task clearly calls for a schedule or event trigger. Pass dynamic values through `{{trigger.payload.<name>}}`.
- For shell commands, use `command_gate` with `command` as an explicit argv array and a required `cwd` (never a shell string that concatenates untrusted text). Set `risk: "low"` for read-only commands. Any mutating command requires `risk: "high"`, an upstream `ask_owner` node, and `approvalNode` set to that `ask_owner` node's id.
- For pure data transforms (filtering, parsing, counting), prefer a `code` node over an LLM prompt.

Run this mandatory sanitization check on every node before saving:
- **No hardcoded secrets**: zero tokens, API keys, passwords, bearer headers, or session cookies. Reference Sindri connections or runtime inputs instead.
- **No hardcoded personal paths**: zero `/Users/<name>/...`, `/home/<name>/...`, or temporary worktree paths. Use `{{trigger.payload.<field>}}` or repo-relative paths.
- **No hardcoded one-off IDs**: replace specific PR numbers, commit SHAs, branch names, or issue keys with `{{trigger.payload.<field>}}`.

Validate every candidate spec with `mcp: sindri/workflow_validate` (passing `spec`). When the MCP tool is unavailable, write a temporary file at `$AW_DIR/harvest/.validate-<slug>.json`, run `sindri wf validate "$AW_DIR/harvest/.validate-<slug>.json" --json`, and delete `.validate-<slug>.json` immediately after validation (whether it passes or fails). Fix every validator finding before saving. If both MCP and the `sindri` CLI are unavailable, record the draft as unvalidated rather than claiming schema validation passed.

**When owner input is required** (for example, a candidate runs a high-risk mutating command whose approval policy is unclear, or two existing workflows overlap and it is ambiguous which one to update):
- Under `AW_RESULT_SKILL=harvest-workflow`: write the single clarifying question into `"waiting"` in `AW_RESULT_FILE` (with `verdict: blocked`, `action: blocked`, `harvested_count: 0`, `workflows: []`), print the `aw-result` block, and end the turn. Never call AskUserQuestion.
- On a board card (outside `AW_RESULT_SKILL`): call `mcp: sindri/board_card_finish` with `skill: "harvest-workflow"`, `outcome: "needs-answer"`, and a concise `note`, then complete the [Result block](#result-block) (with `verdict: blocked`, `action: blocked`, `harvested_count: 0`, `workflows: []`) before ending the turn.
- On an interactive standalone run: **Ask the user** before saving.

### 4. Save the workflow draft and record the harvest

- **If Sindri is unreachable** (neither MCP nor CLI could list workflows in Step 2, or Sindri cannot save): write each candidate draft JSON to `$AW_DIR/harvest/<slug>.json`, state clearly whether schema validation ran or was skipped (`unvalidated`), write the harvest record, and go to Step 5 with `verdict: blocked`, `action: blocked`, `harvested_count: 0` (even under `--dry-run`), noting the `sindri wf create <slug> --file <path>` import command.
- **Under `--dry-run`** (when Sindri was reachable and deduplication ran): do not save to Sindri. Write the harvest summary to `$AW_DIR/harvest/harvest-<timestamp>.md` and go to Step 5 with `verdict: dry-run`, `action: dry-run`, `harvested_count: 0`, and the candidate slugs in `workflows`.
- **Create**: call `mcp: sindri/workflow_create` with `slug` and `spec` (saves off/draft at revision 1; do not activate it automatically so the owner can review first).
- **Update**: call `mcp: sindri/workflow_replace` with `slug`, `baseRevision`, and `spec`, or call `mcp: sindri/workflow_apply_ops` for small edits with `slug`, `baseRevision`, and `ops`. On a stale `baseRevision` conflict, re-read the workflow once with `workflow_get`, rebase the edit onto the new revision, and retry once.
- **Partial write recovery**: when saving multiple candidates and a later create or update fails after an earlier one already succeeded, still write `$AW_DIR/harvest/harvest-<timestamp>.md` documenting both the saved workflow(s) and the failed slug/reason, and report the actual `harvested_count` and saved `workflows` with `verdict: blocked` rather than resetting them to `0`.

Write a short harvest record to `$AW_DIR/harvest/harvest-<timestamp>.md` (source `$SHARED_DIR/repo-slug.sh` first to resolve `$AW_DIR`; use the Write tool) noting:
- Branch / task context inspected
- Each created or updated workflow (`slug`, action, revision, trigger payload parameters, sanitization verified)
- Any duplicates skipped (naming the matching workflow slug or `commands.json` entry id) and any failed or offline drafts

### 5. Finish (board card handoff and Result block)

**Board column handoff:** when running as a board column skill (the prompt names a board card or asks you to finish the column skill), call `mcp: sindri/board_card_finish` (using the launch-scoped `sindri-launch` MCP server when present) with:
- `skill: "harvest-workflow"`
- `outcome: "done"` when workflows were harvested, skipped cleanly as no-op, or previewed with `--dry-run`
- `outcome: "blocked"` when Sindri was unreachable and the check or save could not run
- `outcome: "needs-answer"` when waiting on an owner decision (include `note`)

Then complete the [Result block](#result-block).

## Report

```
harvest-workflow: <verdict>
Checked: <N existing workflows>, <M commands.json entries>
Harvested: <slug> (created rev 1 | updated rev N) | none
Skipped: <duplicate or one-off reason> | none
Record: <$AW_DIR/harvest/harvest-<ts>.md> | none
```

## Rules

- Keep no-op runs fast. When the task ran no throwaway scripts or repeated loops, skip immediately and report `done`.
- Never activate a newly created workflow automatically; leave it as a draft (`off`) for owner review.
- Never embed secrets, credentials, personal home paths, or single-ticket IDs in a saved workflow.
- Never modify committed source files, commit, push, or open a pull request.
- Never duplicate an existing workflow in `sindri wf list` or an entry in `.agentic-workflow/commands.json`.

## Next steps

- Review and activate any drafted workflow in Sindri (`sindri wf show <slug>` then `sindri wf activate <slug>`).
- `/simplify`: if the branch still needs cleanup before opening or updating a PR.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/harvest-workflow-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=harvest-workflow`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`harvest-workflow`), `verdict` (`harvested`, `skipped`, `dry-run`, or `blocked`), `action` (`created`, `updated`, `skipped`, `dry-run`, or `blocked`), `harvested_count` (integer count of workflows created or updated; `0` when skipped, dry-run, or blocked), `workflows` (list of created, updated, or candidate workflow slugs; `[]` when none), `artifacts` (absolute paths of harvest records or draft spec files written; `[]` when none), `summary` (one line describing what was harvested or why nothing qualified).

```aw-result
{
  "skill": "harvest-workflow",
  "verdict": "harvested",
  "action": "created",
  "harvested_count": 1,
  "workflows": ["verify-migration-drift"],
  "artifacts": ["/home/u/.agentic-workflow/acme-api/harvest/harvest-20261230-120000.md"],
  "summary": "Created draft Sindri workflow verify-migration-drift (rev 1) from the repeated schema check loop."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
