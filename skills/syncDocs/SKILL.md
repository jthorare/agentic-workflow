---
name: syncDocs
description: Post-ship documentation updater — refreshes README, ARCHITECTURE.md, CHANGELOG, and AGENTS.md (the repo agent-instructions file) to reflect recent changes.
argument-hint: "[release-id] [--scope readme,architecture,changelog,agents] [--since <ref>] [--commit]"
allowed-tools: Bash(git *), Bash(gh *), Bash(ls *), Bash(grep *), Bash(mkdir *), Bash(SHARED_DIR=*), Bash(source *), Agent, Read, Write, Edit, Glob, Grep
---
<!-- MEMORY: SKIP -->

# Sync Documentation

Refreshes project documentation to reflect recent changes. Updates only the sections that are stale — does **not** rewrite entire files.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

**Writing rules:** write every doc, spec and PR body this skill makes in the toolkit's plain style, `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/config/packs/style/plain/voice.md`: short sentences, one term per meaning, steps as numbered lists, and a tldraw diagram where a picture explains it better (pick its format with `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md`).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Under Sindri (`AW_RESULT_SKILL=syncDocs`)

The `pr` argument identifies the checked-out PR. Stay in the supplied worktree. Use the merge base
of the local default branch and HEAD as `--since`. If the PR or base is ambiguous, return `waiting`.
Replace Step 4 in this mode. Never create a branch or another PR. Before returning `status: no_change` for unchanged docs, check for a pending docs commit from a failed push.
On a retry, publish that commit to the same confirmed PR branch without creating another commit.
If publication is uncertain, return `waiting`. Only return `no_change` when no work remains.
For changed docs in full git mode, commit only those files and push HEAD to the supplied PR branch
(`AW_SINDRI_PR_BRANCH`). Return `status: done` only after the push succeeds. If the destination is missing,
the worktree has unrelated edits, or the push fails, return `waiting`. In readonly mode follow Git mode
below and return `waiting` if publication is needed. Never push to the default branch.

For any question, use the [Result block](#result-block) `waiting` field and stop. Skip interactive prompts.

## Step 1: Parse Arguments

- **Release-id** (positional, optional) — canonical CD7 form `<ISO-date>-<short-sha>`. Passed by `/canary` on HEALTHY. The report in Step 5 is written **inside** `releases/<release-id>/` so the whole release stays in one folder.
- `--since <ref>` (optional) — the git ref the change range starts from. `/canary` passes the release's merge SHA so the docs sync covers exactly the shipped release, not an unrelated tag range.
- `--commit` (optional) — commit doc changes directly to the current branch. **Default (flag absent): branch + PR** (this toolkit ships a block-push-main hook; committing to main post-merge would be blocked anyway).
- `--scope` — accepted values (comma-separated, case-insensitive):

| Value | Target file |
|-------|-------------|
| `readme` | `README.md` |
| `architecture` | first file matching the glob `{,planning/,docs/}ARCHITECTURE.md` |
| `changelog` | `CHANGELOG.md` |
| `agents` (alias: `claude`) | `AGENTS.md` — the canonical repo-instructions file. If `AGENTS.md` is absent, fall back to `CLAUDE.md`; if `CLAUDE.md` is a symlink to `AGENTS.md` or only an `@AGENTS.md` import stub, edit `AGENTS.md` and never edit `CLAUDE.md` itself |

Default (no `--scope` provided): all four documents.

If a target file does not exist in the repo, skip it and note it in the report.

## Step 2: Gather Changes

Determine the range of recent changes. The full diff goes to a file, never into the conversation: a release diff runs to thousands of lines, and only the doc updaters need slices of it.

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"; source "$SHARED_DIR/repo-slug.sh"
# --since <ref> wins; else last tag; else last 20 commits
LAST_REF="{--since ref if provided}"
[ -n "$LAST_REF" ] || LAST_REF=$(git describe --tags --abbrev=0 2>/dev/null || echo "HEAD~20")
mkdir -p "$AW_DIR/releases"
PATCH="$AW_DIR/releases/sync-docs.patch"
{ git log --format='commit %H%n%s%n%n%b' "$LAST_REF"..HEAD; git diff "$LAST_REF"..HEAD; } > "$PATCH"
git log --oneline "$LAST_REF"..HEAD                        # commit summaries
git diff --stat "$LAST_REF"..HEAD                          # file-level change stats
git diff --name-status --diff-filter=AD "$LAST_REF"..HEAD  # added and deleted paths, for Step 3.5
echo "patch: $PATCH ($(wc -l < "$PATCH") lines)"
```

Keep the commit list, the stat, the added and deleted paths and the patch path. These four go to every update in Step 3. To see one file's change, run `git diff "$LAST_REF"..HEAD -- <path>` or read a slice of the patch file; never print the whole diff.

## Step 3: Spawn Update Agents

**Spawn a subagent** (tier: fast) per target document that exists, and **Dispatch in parallel**, per `_shared/parallel-dispatch.md`. A doc update is a bounded edit with a clear source, so it needs no large model. A host with no subagent tool runs the same updates one after another in the main session.

Each agent's brief holds:
- The target document's path (the agent reads it itself)
- The commit list, the diff stat and the added and deleted paths from Step 2
- The patch path `$AW_DIR/releases/sync-docs.patch`, passed by path per `_shared/parallel-dispatch.md` rule 7, with this rule: read only the slices the document needs (grep the patch for a path, or `git diff "$LAST_REF"..HEAD -- <path>`); never read the whole patch
- Specific instructions per document type (below)

**Common rules (append to every agent prompt):** make targeted in-place edits — do NOT rewrite the entire file; answer in the shape from `_shared/thin-orchestrator.md` "The subagent's answer", with the summary line `UPDATED <path>: <what changed>` or `NO_CHANGES` (subject to the Step 3.5 post-check).

### README Agent

> You are updating `README.md` to reflect recent code changes. You have the file path, the list of recent commits, the diff stat and the patch file path.
>
> Rules:
> - Keep the existing document structure intact.
> - Update feature lists, badges, and setup instructions ONLY if the recent changes affect them.
> - Add new sections only if a major new feature was introduced.
> - Remove references to features/files that no longer exist.

### ARCHITECTURE Agent

> You are updating the resolved ARCHITECTURE.md (first match of `{,planning/,docs/}ARCHITECTURE.md`) to reflect recent code changes. You have the file path, the list of recent commits, the diff stat and the patch file path.
>
> Rules:
> - Update the directory tree if files/directories were added, removed, or moved.
> - Update component descriptions if their responsibilities changed.
> - Update key rules or patterns if new ones were introduced or old ones changed.

### CHANGELOG Agent

> You are updating `CHANGELOG.md` to reflect recent changes. You have the file path and the list of recent commits; the patch file path is there when a commit message is unclear.
>
> Rules:
> - Append a new entry at the top of the changelog (after the title/header).
> - Use today's date and the version from package.json, Cargo.toml, pyproject.toml, or similar if available. If no version file exists, use "Unreleased".
> - Categorize changes using Keep a Changelog format: Added, Changed, Fixed, Removed.
> - Derive entries from commit messages. Group related commits.
> - Do NOT modify existing entries.
> - If the changelog does not exist, create it with a standard header and the new entry.
> - `NO_CHANGES` is only valid when the range contains nothing meaningful (e.g., only CI/chore commits).

### AGENTS.md Agent

> You are updating `AGENTS.md` (or the resolved fallback from Step 1) to reflect recent code changes. You have the file path, the list of recent commits, the diff stat and the patch file path.
>
> Rules:
> - Update the architecture tree if files/directories were added, removed, or moved.
> - Update the commands section if new scripts were added or existing ones changed.
> - Update patterns section if new patterns were introduced.
> - Update tech stack if dependencies changed significantly.

## Step 3.5: NO_CHANGES Post-Check

An agent may not return `NO_CHANGES` unconditionally — verify it. From the Step 2 added paths, collect **new paths and new scripts** (added files/directories; new entries in `package.json` `scripts`, `Makefile` targets, etc.). For each doc whose agent returned `NO_CHANGES`, grep the target doc for those additions **where that doc type should mention them** (README: commands/features; ARCHITECTURE: directory tree; AGENTS.md: commands/structure; CHANGELOG: any non-chore commit). If a relevant addition is absent, the `NO_CHANGES` claim is a violation: **re-dispatch that agent once**, listing the specific missed paths/scripts. If it still returns `NO_CHANGES`, record the discrepancy in the report instead of silently accepting it.

## Step 4: Commit

After all agents complete, check if any files were modified:

```bash
git status --porcelain README.md CHANGELOG.md AGENTS.md CLAUDE.md {resolved ARCHITECTURE path}
```

If no docs were changed, note "No updates needed" and skip to Step 5.

If docs were changed — **default path (no `--commit`)**: create a branch and open a PR (post-merge you are on the default branch, and this toolkit's block-push-main hook would reject a direct push anyway):

```bash
git checkout -b docs-sync-{release-id or timestamp}
git add README.md CHANGELOG.md AGENTS.md CLAUDE.md {resolved ARCHITECTURE path} 2>/dev/null
git commit -m "docs: sync documentation with recent changes"
git push origin docs-sync-{release-id or timestamp}
gh pr create --title "docs: sync documentation" --body "Automated docs sync via /syncDocs for {release-id or ref range}."
```

**With `--commit`**: add + commit directly on the current branch (no push, no PR). Only add files that exist and were modified. Capture the commit SHA (or PR URL).

## Step 5: Report

Resolve the release dir and write the report **inside it** (one-folder-per-release invariant, CD7):

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
RELEASE_DIR="$AW_DIR/releases/{release-id}"  # arg wins; else newest releases/<ISO-date>-<short-sha>/ dir; else mint from tip SHA
[ -n "{release-id}" ] || RELEASE_DIR=$(ls -1dt "$AW_DIR/releases/"*/ 2>/dev/null | head -1)
[ -n "$RELEASE_DIR" ] || RELEASE_DIR="$AW_DIR/releases/$(date +%F)-$(git rev-parse --short HEAD)"
mkdir -p "$RELEASE_DIR"
```

Write `$RELEASE_DIR/docs-sync.md`:

```markdown
# Documentation Sync

- **Date:** {ISO timestamp}
- **Release:** {release-id or "n/a (standalone)"}
- **Ref range:** {LAST_REF}..HEAD
- **Patch:** {$AW_DIR/releases/sync-docs.patch} ({N} lines)
- **Commit:** {SHA / PR URL / "no commit needed"}
- **NO_CHANGES post-check:** {clean / re-dispatched agents + outcome / recorded discrepancies}

## Documents Updated

| Document | Status | Changes |
|----------|--------|---------|
| README.md | {updated/skipped/not found} | {brief description or "—"} |
| {resolved ARCHITECTURE path} | {updated/skipped/not found} | {brief description or "—"} |
| CHANGELOG.md | {updated/created/skipped/not found} | {brief description or "—"} |
| {resolved AGENTS.md path} | {updated/skipped/not found} | {brief description or "—"} |
```

Print a summary to the user:

```
Docs synced.
  Updated: {list of updated docs}
  Skipped: {list of skipped/unchanged docs}
  Commit:  {SHA | PR URL | "no changes"}
  Report:  {RELEASE_DIR}/docs-sync.md
```

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/weeklyRetro` — if end of week, run the retrospective

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"
echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/syncDocs-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

When the gate prints `AW_RESULT_SKILL=syncDocs`, use `AW_RESULT_FILE` instead of the timestamped file.
Write the same JSON keys and values as the reply. For a question include `"waiting"` with a non-empty,
one-line question and the result so far. Do not ask the user interactively in this mode. Omit `waiting` on completion.

Keys: `skill` (`syncDocs`), `artifacts` (absolute paths: the doc files it changed, `$AW_DIR/releases/<release-id>/docs-sync.md` and `$AW_DIR/releases/sync-docs.patch`), `summary` (one line),
plus `docs_changed` (list of doc paths changed).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.

```aw-result
{
  "skill": "syncDocs",
  "status": "done",
  "docs_changed": [
    "README.md"
  ],
  "artifacts": [
    "/abs/repo/README.md",
    "/abs/releases/42/docs-sync.md",
    "/abs/releases/sync-docs.patch"
  ],
  "summary": "Documented the CSV export command."
}
```
