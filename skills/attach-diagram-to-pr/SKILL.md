---
name: attach-diagram-to-pr
description: "Use when an open pull request needs a picture of the change in its description: how the pieces connect, what the flow is, a before and after. Draws it from Mermaid or a tldraw file with the system-design tools, uploads the image to the PR and puts it in the Media section between marker comments, keeping the rest of the description. Not for screenshots of a running app (ui-evidence)."
argument-hint: "[<pr>] [--spec <file.mmd|file.tldraw>] [--key <name>] [--alt <text>]"
allowed-tools: Agent, Read, Write, Glob, Grep, Bash(git *), Bash(gh *), Bash(node *), Bash(bash *), Bash(SHARED_DIR=*), Bash(source *)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# attach-diagram-to-pr

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

The PR template asks for a diagram in its Media section for any change that has structure worth a picture. This skill makes that diagram, uploads it and puts it in the PR description without touching the text around it. A re-run with the same key replaces only that diagram.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything below, including the PR edit.
- `readonly`: draw the diagram and write the new body to `$AW_DIR/diagrams/<pr>/body.md`. Do not edit the PR. Print the `gh pr edit` command under a `Would run:` heading and set `verdict` to `drafted`.

## Steps

### 1. Find the PR and the diagram source

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
PR="${PR_ARG:-$(gh pr view --json number -q .number)}"
KEY="${KEY_ARG:-overview}"
gh pr view "$PR" --json number,title,body,headRefName,baseRefName,url
gh pr diff "$PR" --name-only
```

With no PR for the current branch, stop: `verdict: blocked`, summary "no open PR for this branch".

Pick the source:

1. `--spec <file>`: a `.mmd` Mermaid file or a `.tldraw` file you were given.
2. Otherwise write one. Pick the format from the question the picture answers (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md`); a flowchart is not the default. Read the PR diff (a subagent when it is large) and draw what a reviewer cannot see in the files: the data flow, the call path, the state lifecycle or the stack order. Keep it to 12 nodes. One idea per diagram. Write `$AW_DIR/diagrams/<pr>/<key>.mmd` (flowchart or `stateDiagram-v2`). The key defaults to `overview`.

### 2. Render it

Pick the diagram type from the question it answers (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md`). A flow, an architecture or a before-and-after goes through the tldraw tools of the system-design skill:

```bash
D="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design/scripts"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design" scripts/draw_diagrams.mjs || exit 3
node "$D/draw_diagrams.mjs" --spec "$AW_DIR/diagrams/$PR" --out "$AW_DIR/diagrams/$PR/out" --only "$KEY" --theme light
```

Exit 0 writes `out/<key>.svg`. Exit 1 means the tldraw app is not running, and exit 3 means a diagram over the node cap: split it. When tldraw is not available, render the `.mmd` with `mmdc -i <key>.mmd -o out/<key>.svg` if `mmdc` exists; with neither, stop with `blocked` and say what to start. Never draw the picture by hand-writing SVG.

A `.tldraw` file you were given exports to SVG with the tldraw tools. Convert the SVG to PNG with `rsvg-convert` or `magick`: PNG renders everywhere on GitHub. With neither installed, stop with `blocked` and name them, before you touch the description. Look at the image once before you upload it. A diagram with overlapping labels is not done.

### 3. Splice it into the description

The description holds one block per diagram, between marker comments:

```
<!-- aw-diagram:<key>:start -->
![<alt>](./<key>.png)
<!-- aw-diagram:<key>:end -->
```

1. Read the current body: `gh pr view "$PR" --json body -q .body > "$AW_DIR/diagrams/$PR/existing.md"`.
2. Build the new body. When both markers for `<key>` are there, replace only what sits between them. When neither is there, put the block under the `## Media` heading, after the template's comment, or at the end of the body when there is no such heading. When only one marker is there, stop with `blocked`: say which and do not guess.
3. Write the result to `$AW_DIR/diagrams/$PR/body.md`.

### 4. Upload and save

```bash
gh pr edit "$PR" --body-file "$AW_DIR/diagrams/$PR/body.md" --attach "$AW_DIR/diagrams/$PR/out/<key>.png#<alt>"
```

`gh` uploads the file and rewrites the `./<key>.png` reference to the hosted URL (needs `gh` 2.102 or newer). For a Linear issue instead of a PR, use the Linear `prepare_file_upload` tool and put the returned Markdown in the description.

Read the body back (`gh pr view "$PR" --json body -q .body`). Check three things: the block is there once, the image URL starts with `https://`, and the text outside the markers did not change. Report any miss.

## Rules

- Never replace the whole description. Only the lines between this key's markers change.
- One diagram per key. A second picture gets a second key.
- Alt text says what the picture shows, not "diagram".
- Under `AW_GIT_MODE=readonly` the PR stays as it was.

## Next steps

- `/review`: the diagram helps the reviewers check intent against the diff.
- `/prChampion`: drive the PR to merge-ready.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/attach-diagram-to-pr-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`attach-diagram-to-pr`), `artifacts` (absolute paths: the rendered image and the new body), `summary` (one line), plus `verdict` (`attached`, `drafted` under readonly, or `blocked`); `pr` (the PR number); `key` (the diagram key).

```aw-result
{
  "skill": "attach-diagram-to-pr",
  "verdict": "attached",
  "pr": 412,
  "key": "overview",
  "artifacts": ["/home/u/.agentic-workflow/acme-api/diagrams/412/out/overview.png", "/home/u/.agentic-workflow/acme-api/diagrams/412/body.md"],
  "summary": "Attached the overview diagram to PR 412 under Media; the rest of the description is unchanged."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
