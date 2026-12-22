---
name: enhancePrompt
description: "Use when the user wants a request rewritten, or a standalone prompt written for a fresh session, with project context first: what the docs say, constraints, scope and done-criteria, so another agent can run it. It only writes the prompt; it does not do the task or interview the user (that is withInterview)."
argument-hint: [prompt-to-enhance]
allowed-tools: Agent, Read, Write, Glob, Grep, AskUserQuestion, Bash(git *), Bash(ls *), Bash(mkdir *), Bash(date *), Bash(SHARED_DIR=*)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# enhancePrompt

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Finds the project docs, reads the ones that matter for the request, and rewrites the request with their constraints,
conventions and done-criteria before any work starts. A subagent reads the docs. This session sees only the prompt
file's path and a short block, so the session that runs the task starts nearly clean. Contract:
`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/thin-orchestrator.md`.

## Steps

### 1. Pick the prompt file

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
mkdir -p "$AW_DIR/prompts"
echo "prompt-file: $AW_DIR/prompts/$(date +%Y%m%d-%H%M%S).md"
```

### 2. Discover and read the docs in a subagent

**Spawn a subagent** (tier: fast) to find the docs, read the relevant ones and write the prompt file. Its brief:

1. Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/enhancePrompt/discovery-brief.md` and follow it.
2. The request, word for word: `<the user's request>`.
3. The working directory, and `PROMPT_FILE=<the path from step 1>`.

Read only its answer: `verdict`, `artifact`, `docs` and the six contract lines. The contract lines are goal, scope,
precedent, constraints, verify and done when. Never open the docs yourself. Open the prompt file only to answer a question those
lines leave open, and then only the lines you need. A host with no subagent tool runs the same brief in this session.

When the answer says `no project docs found`, say so to the user and offer to enhance from the conversation alone.

### 3. Weigh a peer-agent dialogue

Decide from the contract lines whether a peer agent on another provider would help (Codex when you are Claude Code or
Cursor; Claude Code when you are Codex). The user carries the prompt to that session; this skill doesn't send it.
Recommend it **only** when one of these holds:

1. **Cross-domain task:** a second agent in parallel cuts the total time.
2. **Second opinion:** architecture, security-sensitive or unfamiliar code.
3. **Parallel research:** two approaches can be explored at once.
4. **Verification:** "build X, then have the peer agent try to break it".

When one holds, append this section to the prompt file:

```
## Peer-Agent Dialogue Recommended

**Why:** <one sentence: which criterion triggered this>

**Peer agent:** <provider or agent name, e.g. codex>

**What to ask the peer agent:**
<a specific, self-contained prompt to paste into the peer agent's session>

**Expected value:** <what the answer adds: a review, another approach, a parallel build>
```

When none holds, write no such section.

### 4. Show the compact prompt

Print this block, built from the subagent's answer, then the prompt file's path:

```
## Enhanced Prompt

**Original:** <user's exact words>

**Docs:** read <N>, skipped <M> (each one, with why, in the prompt file); or: no project docs found

**Turn-0 contract:**
- **Goal:** <goal line>
- **Scope:** <scope line: in, then out>
- **Precedent:** <precedent line: at least one existing file:line to copy>
- **Constraints:** <constraints line>
- **Verify:** <verify line: at least one command that runs>
- **Done when:** <done when line>

prompt-file: <absolute path>
```

These six lines are the Turn-0 contract (`docs/conventions/prompting-playbook.md` in the toolkit). A `Precedent` line
without a `file:line`, or a `Verify` line without a command, is a gap: say which one is missing under the block. With no
project docs, `Precedent` says `none found` and `Verify` names the check the person must supply.

Add the peer-agent section after it when step 3 wrote one.

### 5. Confirm

**Ask the user:** "Should I proceed with this, or adjust anything?"

When step 3 recommended a peer-agent dialogue and the user confirms, print the handoff:
> In the peer agent's session (e.g. Codex), paste the "What to ask the peer agent" prompt above, and bring its answer
> back here.

Do NOT start the task during this skill.

## Rules

- Generic by design — works for any domain: software, product, business analysis, research, etc.
- Preserve the user's original intent exactly; only add context, never redirect.
- Never read the docs in this session: the subagent reads them and writes the file.
- If the prompt is already detailed, say so and ask if enhancement is still wanted.
- If no docs exist, enhance from what's known in the conversation.

## Next steps

Name the successor skill explicitly — pick the one that matches the enhanced task and pass the persisted prompt file:

- **Invoke skill `withInterview`** with args `<successor-skill> <enhanced prompt path: $AW_DIR/prompts/<ts>.md>` — if requirements still need clarification before executing
- `/officeHours` — if the enhanced prompt describes a feature that needs a spec before implementation
- `/specToProvenPR` — if the enhanced prompt is an approved spec ready to be built and proven
- Otherwise, execute the enhanced prompt from `$AW_DIR/prompts/<ts>.md` directly in this session after the user confirms

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/enhancePrompt-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`enhancePrompt`), `artifacts` (absolute paths: the saved enhanced prompt, the same path as `prompt_path`), `summary` (one line),
plus `prompt_path` (absolute path of the saved enhanced prompt (`$AW_DIR/prompts/<ts>.md`)); `docs_read` (the number of docs the subagent read, from its `docs:` line; 0 when none were found).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
