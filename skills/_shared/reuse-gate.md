# Reuse check and duplicate gate (builder skills)

Builders add code. Duplicated helpers, hooks, queries and constants then reach `/review`, which costs a round to
find what a lookup finds in seconds. Two checks stop that at the source: one before you write, one before you push.
`/review`'s Sprawl & Duplication Gate (`skills/review/SKILL.md`, Step 6.5) is the same check run again on the PR.

Used by `specToProvenPR`, `bugFixOrchestrator` and `addressReview`.

## 1. Before writing: look for what the repo already has

Run this before you create any new file, helper, hook, query, schema or shared constant. A one-line change to an
existing function needs no lookup.

1. Ask Sindri. With the `sindri` MCP server, call `context_query` with the thing's name and its job in plain words,
   then `context_neighbors` on the best hit to see the module that owns the job. Without MCP, run
   `sindri context query "<name and job>" --json`.
2. Search the code by hand: `rg` for the key calls and constants in `packages/`, `shared/`, `lib/` and the sibling
   folders of the file you would edit.
3. Decide. A match that does the job: call it, extend it, or move it to a shared place and call it from both. Never copy it.
   A match that looks close but has different rules behind it: keep your new thing and say why it differs.
4. Record the outcome in your implementation notes, one line per new thing: `reused <symbol> at <path:line>`, or
   `new <symbol>: <why no existing one fits>`. `/review` reads these lines when it judges a duplicate.

When Sindri is not installed or the repo is not indexed, skip step 1, say so in the notes, and do steps 2 to 4.

## 2. Before the push or the PR: run the duplicate gate

Run this once the code is committed and before `git push` or `gh pr create`. It reuses `/review`'s script, so the
state names and the disposition rules are the same:

```bash
TK="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}"
source "$TK/skills/_shared/repo-slug.sh"
REPO="<the checkout or worktree that holds the commits>"   # never assume the current directory
BASE="<the branch or commit the work stacks on>"             # origin/main, the stage's parent branch, or the run's base commit
SRC="$(git -C "$REPO" diff --numstat "$BASE"...HEAD | grep -vE '(^|/)(tests?|__tests__|specs?|fixtures)/|[._-](test|spec)s?\.|\.(md|json|ya?ml|lock)\b' | awk '{s+=$1+$2} END {print s+0}')"
bash "$TK/skills/review/scripts/dup-index.sh" --repo "$REPO" --base "$BASE" --head HEAD \
  --out "$AW_DIR/reuse/$(git -C "$REPO" rev-parse --abbrev-ref HEAD | tr / -)-duplicates.json" --source-lines "$SRC"
```

It runs `sindri index duplicates --repo . --base origin/main --head HEAD --json` once and writes the answer to the file.
`BASE` is the repo's real default branch (`origin/main` for most repos), or the parent branch of a stacked stage, or the run's base commit when the sandbox cannot fetch. `--source-lines` counts changed lines outside tests, docs and data files, as `/review` does. It prints `state`, `findings` and `open_blocking`.

| State | What it means | What you do |
|-------|---------------|-------------|
| `ok` | The index answered for this exact base and head. | `open_blocking=0`: go on. Otherwise collapse each open finding (below). |
| `stale` | The index is older than the merge base. | Collapse the findings it printed. An empty list proves nothing: also run the `rg` search from part 1 on each new symbol. |
| `uncovered` | The index checked 0 symbols while source lines changed. | Same as `stale`: search by hand, and say so. |
| `unavailable` | No answer (`no-sindri`, repo not indexed, bad ref). | Search by hand, and write `duplicate gate: unavailable (<reason_code>)` in your notes. Never record a pass. |

Collapse a `blocking` or `issue` finding that is a logic duplicate: call the existing helper and delete your copy, then
commit and run the gate again. A duplicate in test code is never blocking. When the copy is deliberate, write a
disposition instead: a JSON object `{"<finding id>": {"disposition": "intentional", "reason": "<why>"}}` in a file, and
pass it as `--dispositions <file>`. `intentional` needs a reason, and `reuse` means you collapsed it. A blocking finding
with no disposition stays open, so it counts in `open_blocking`.

Do not push or open the PR with `open_blocking` above 0 unless every open finding has a disposition. Put the gate's
`state`, its finding count and each disposition in the PR notes.
