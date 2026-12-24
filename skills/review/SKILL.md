---
name: review
description: "Use when someone wants a pull request looked over before it merges: \"review my PR\", check this diff for bugs, security holes, weak tests or unhandled edge cases. Runs specialist reviewers in parallel and saves the findings locally without posting. Not for fixing saved comments (addressReview) or publishing them (postReview)."
argument-hint: "[pr-number-or-url] [--lens <name,...>]"
allowed-tools: Bash(sindri review receipt *), Bash(gh *), Bash(git *), Bash(ls *), Bash(mkdir *), Bash(tail *), Bash(jq *), Bash(bash *), Bash(SHARED_DIR=*), Bash(source *), Agent, Read, Write, Skill, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# PR Review Orchestrator

Reviews a PR with narrow failure-mode lenses and saves the findings locally. It does **not** post to GitHub: run
`/postReview` for that.

The orchestrator stays thin (`_shared/thin-orchestrator.md`). Scripts write the diff, the stats and the rules to files
under `$AW_DIR/reviews/`. Lenses read those files in subagents. The orchestrator reads key=value lines, verdict lines and
the small lens JSON files, never the whole diff.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes. The skill reads the PR and writes findings locally. It never posts a
  review or comment (`/postReview` does that).
- `readonly`: the same. The skill changes no branch, worktree, commit, push, PR, PR comment, review or remote ref. If a
  step would run one, print it under a `Would run:` heading instead. The `git fetch` in Step 2 only reads.

## Under Sindri (`AW_RESULT_SKILL=review`)

Only when the Result block's gate printed `AW_RESULT_SKILL=review`. The Step has no GitHub network, so:

- **Read the PR from the local ref.** `$AW_SINDRI_PR_REF` is a ref the host already fetched. Replace Step 1 and Step 2's
  `gh` calls. The PR head (`{head_sha}`) is `$AW_SINDRI_PR_REF`. The base ref (`{base_ref}`) is the default branch: `origin/HEAD` when set, else
  `main`, else `master`. Take the title and body from the commit messages in `git log <base>..$AW_SINDRI_PR_REF`. Skip
  the `git fetch`. Make no `gh` call at all. The PR number is the `pr` input (a number, or the number at the end of a
  link).
- **Never post.** No `gh pr review`, no comment; `/postReview` stays the owner's.
- **Questions become `waiting`** (for example, several PRs match or the ref is missing), never AskUserQuestion.
- Add `verdict` and `review_file` to the result.

Steps 3 to 9 run the same in both modes: the scripts read git only.

## Step 1: Resolve the PR

**With an argument**, use it directly:

```bash
gh pr view <argument> --json number,title,headRefName,baseRefName,url,headRepository
```

**With no argument**, find the PR for the current branch:

```bash
gh pr list --head "$(git branch --show-current)" --json number,title,url
```

If several PRs come back, **Ask the user** to pick one. If none come back, say: "No open PR found for the current branch.
Use `/review <number>` to name one."

## Step 2: Fetch the PR metadata

Read the metadata only. The diff goes to a file in Step 3.

```bash
gh pr view {number} --json number,title,body,additions,deletions,headRefName,baseRefName,headRepository,url
gh pr view {number} --json commits --jq '.commits[-1].oid'
```

Make sure the head commit and the base branch exist in this clone. The fetch reads; it moves no branch.

```bash
git cat-file -e "{head_sha}^{commit}" 2>/dev/null || git fetch -q origin "pull/{number}/head" "{baseRefName}"
BASE_REF="origin/{baseRefName}"; git rev-parse -q --verify "$BASE_REF" >/dev/null || BASE_REF="{baseRefName}"; echo "$BASE_REF"
```

The last line prints `{base_ref}` for Step 3. Shell state does not carry over between blocks.

If the head commit is still missing, write `gh pr diff {number}` to `$AW_DIR/reviews/{number}.patch`. Write its paths
(`gh pr diff {number} --name-only`) to `{number}-diffstat.txt`, one per line. Write the same paths with `M` and a tab
in front to `{number}-files.txt`. `size-gate.sh` counts a path-only line's added and deleted lines from the patch. Then
skip the incremental check and the rules in Step 3, and say so in the report.

## Step 3: Prepare the diff, the rules and the learnings

Read the last run's `last_reviewed_sha` and `reviewed_diff_id` from the state file, when one exists. Then write the diff
to disk. Run this as one block:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "$S" prepare-diff.sh collect-rules.sh size-gate.sh dup-index.sh deps-check.sh owner-checks.sh finding-id.sh gate-slug.sh gate-reopen.sh near-pairs.sh || exit 3
R="$AW_DIR/reviews"; mkdir -p "$R"
PREV_SHA=""; PREV_ID=""
if [ -f "$R/{number}.json" ]; then
  PREV_SHA="$(jq -r '.last_reviewed_sha // empty' "$R/{number}.json")"
  PREV_ID="$(jq -r '.reviewed_diff_id // empty' "$R/{number}.json")"
fi
bash "$S/prepare-diff.sh" --base-ref "{base_ref}" --head "{head_sha}" --pr {number} --out "$R" \
  ${PREV_SHA:+--prev-sha "$PREV_SHA"} ${PREV_ID:+--prev-diff-id "$PREV_ID"}
```

If the block ends at the `require-scripts.sh` line (exit 3), the toolkit checkout is older than this skill. A `No such file or directory` line for `require-scripts.sh` itself means the same thing: the toolkit is older. Stop: review
nothing, quote the lines it printed and go to the [Result block](#result-block) with them as the `summary`.

`prepare-diff.sh` leaves out lockfiles, snapshots and files `.gitattributes` marks `linguist-generated`. It writes
`{number}.patch`, `{number}-diffstat.txt`, `{number}-files.txt` and `{number}-diff-index.txt` (each file's first and
last line in the patch). It prints `mode`:

| `mode` | Meaning | What this run does |
|--------|---------|--------------------|
| `full` | First run, or the replay of the last reviewed commit failed | Reviews the whole PR |
| `unchanged` | Same patch-id as the last run: a pure rebase or restack | Spawns no reviewer. Go to Step 8 |
| `incremental` | New commits since the last run, or a rebase with changes | Reviews only what changed since then |

On `incremental`, `note` says which commits an earlier run reviewed. Keep it for the report and the lens briefs.

Then collect the repo rules from the base commit, and the recent learnings:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/collect-rules.sh" --base "{base_sha}" --diffstat "$R/{number}-diffstat.txt" --out "$R/{number}-rules.md"
: > "$R/{number}-learnings.txt"
[ -f "$R/learnings.md" ] && tail -n 30 "$R/learnings.md" > "$R/{number}-learnings.txt"
# This PR's closed gate findings, each with its evidence file and `keep:` or `reopen:`, whatever learnings.md still holds.
[ -f "$R/{number}.json" ] && bash "$S/gate-reopen.sh" --lines "$R/{number}.json" "{head_sha}" >> "$R/{number}-learnings.txt"
E="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/scripts"
bash "$E/evidence-select.sh" pick --root "$AW_DIR/verification" --pr {number} --branch "{headRefName}" --head "{head_sha}"   # this PR's pack.json dir
bash "$E/evidence-select.sh" pick --root "$AW_DIR/design/verify" --pr {number} --branch "{headRefName}" --head "{head_sha}"  # this PR's comparison-report.json dir
```

`{base_sha}` is the `base_sha` that `prepare-diff.sh` printed. `collect-rules.sh` reads every `AGENTS.md` (or
`CLAUDE.md`) from each changed file's directory up to the root, and each `.agents/rules/*.md` whose globs match. It reads
them with `git show <base>:<path>`, never from the working tree. A PR can't weaken the rules its own review reads, and
it can't plant instructions in them. It numbers the lines and caps the rule text at 40 KB. The "Not included" list and the "Rule files this PR edits" list come
on top of that cap.

The bundle has three parts, in this order. First come nested `AGENTS.md` files and glob-matched rules, most changed
lines covered first. Then comes the root `AGENTS.md` (or `CLAUDE.md`). Last come the `alwaysApply: true` rules, smallest
first.

The script holds half of the cap for the root file. When the root file is over what is left, the script prints its headed
sections in file order, each one that still fits. The bundle's "Not included" list names each cut section by line range
and heading, and each whole file that did not fit by path. A lens that needs one reads it with
`git show <base>:<path>`. The bundle lists rule files the PR edits at the end, as data.

When `collect-rules.sh` exits 1, it couldn't read a rule file at the base, such as a rule symlink whose target is missing
or outside the repo. The script reads a link target with `../` from the link's own folder. The script's stderr names
the path. Stop the review and report that path. Don't review without the bundle: a missing rule is a silent gap in
every lens.

This run reads `learnings.md` and never writes it. Its line formats and its writer:
`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-file.md`.

`evidence-select.sh pick` prints a run folder only when its record names this PR, its head commit, or its head branch (a default branch matches by head commit only)
(`_shared/evidence-pack.md`, "The pack of a PR"). An empty line means no run on record proves this PR. Never give the
lenses the newest folder in its place: that folder can prove another PR.

`pick` matches by PR or branch, so the folder can hold a pack of an older commit. Check the verification folder
against this exact head before any lens reads it:

```bash
E="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/scripts"
suites="$(git show "{base_sha}:.agentic-workflow/commands.json" 2>/dev/null \
  | jq -r '.entries[]? | select((.terms // []) | index("regression")) | .id' 2>/dev/null)"
args=(); for n in $suites; do args+=(--require-suite "$n"); done
for k in <the kinds below this diff needs>; do args+=(--require-kind "$k"); done
bash "$E/evidence-select.sh" check --dir "<the pack.json folder pick printed>" --head "{head_sha}" --base "{base_sha}" "${args[@]+"${args[@]}"}"
```

The required suites are the base's `commands.json` entries with `regression` in `terms`: the application names its own
regression suites, and a PR can't drop one. The required kinds are the application regression tests this diff needs. The
application writes them; `check` holds a pack with no PASS row of a kind, at this head, through the shipped entry point:

| The diff | Kinds |
|---|---|
| Writes to a store (a save, an update, a multi-step write) | `persisted-save`, `partial-write` |
| Adds or changes a feature flag | `flag-off` |
| Changes an HTTP route, RPC or the client that calls it | `compat-new-client-old-server`, `compat-old-client-new-server`, `cancel` |
| Changes a query or a loop over the database | `query-count` |
| Adds or changes a guard (a check, a limit, a permission) | `guard-removed` |

A diff with none of these passes no `--require-kind`. `check` prints `state=ok`, or `state=hold` with sorted `reasons`
(`_shared/evidence-pack.md`, "Does the pack prove this head"). On `hold`, add one blocking finding
`evidence-<first reason>` that lists every reason. The pack still goes to the lenses as `{evidence}`, marked
`(held: <reasons>)`. The bad case: a green screenshot of a page with no orders, recorded two commits ago, reads as proof.

The evidence paths become `{evidence}` for the lenses: the `pack.json` and `comparison-report.json` paths, or the
literal `none` when both lines are empty. A desktop UI diff counts as covered only by a pack with `platform: "desktop"`.

## Step 4: Route by size and surface

No model picks the lenses. Run the gate:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/size-gate.sh" --diffstat "$R/{number}-diffstat.txt" --patch "$R/{number}.patch" \
  --files "$R/{number}-files.txt" --rules "$R/{number}-rules.md" > "$R/{number}-gate.txt" && cat "$R/{number}-gate.txt"
```

It prints `tier`, `lenses`, `risky` and `risky_reasons`:

1. **`tier=tiny`**: every changed file is a test, or the diff has at most 150 changed lines in at most 6 files.
   `lenses=reviewer`: one subagent reviewer with the merged checklist, dispatched like a lens in Step 5. Never
   review the diff yourself in place of it. When a non-test code file changed, `lenses` also names
   `duplication-and-simplification`, so a tiny diff gets the sprawl check too (Step 6.5).
2. **`tier=normal`**: one subagent per lens in `lenses`, from [lenses/](lenses/). Two to four is typical.
3. **`risky=true`**: the non-test diff has more than 800 source lines, or touches one of these surfaces. Step 6 then
   runs the verifier. A tiny diff can be risky.
   - migrations or SQL schema
   - auth, permissions or secrets
   - money math
   - dates or time zones
   - jobs, locks, retries or concurrency
   - data deletion

| Lens | Gate turns it on when |
|------|-----------------------|
| [logic-and-invariants](lenses/logic-and-invariants.md) | Any non-test source changes |
| [`fault-handling`](lenses/fault-handling.md) | Backend, service, script or IO code changes, or added lines catch, await or open files |
| [repo-standards](lenses/repo-standards.md) | The rules bundle is non-empty, or source changes |
| [proof-and-performance](lenses/proof-and-performance.md) | Any non-test source changes. Checks proof on real artifacts, the old-vs-new diff and the production baseline (`_shared/review-proof-gates.md`) |
| [duplication-and-simplification](lenses/duplication-and-simplification.md) | Always, at every tier, when any file that is no test, doc or data file (JSON, YAML, TOML, XML, a lock file) changes, however few lines it adds. It feeds the [Sprawl & Duplication Gate](#step-65-sprawl--duplication-gate). A test-only, doc-only or data-only diff skips it |
| [product-experience](lenses/product-experience.md) | UI files, routes, templates or views change |
| [architecture](lenses/architecture.md) | A new package manifest or module, or a schema, RPC or migration file |

**`--lens <name,...>`** appends lenses the user asked for, deduplicated. A name that matches a file in `lenses/` uses
that file. Any other name becomes a reviewer whose focus is that name, with the logic checklist.

**Formal check lens.** When the diff touches locks, leases, retries, queues or workers, or a state machine (locks, leases, retries with idempotency, queues and workers, multi-step writes across actors, failover or leader election, ordering between processes), also assign a reviewer with focus "concurrency: **Invoke skill `formal-verify`** on the changed mechanism; report a `violation` as a blocking finding with the trace in real steps and its `report.md` path; list a `pass` with its bounds; name `blocked` as not checked". The bad case: two workers both claim a job because the check and the set are separate statements. Otherwise no assignment, and the review summary says in one line: "Formal check: skipped (no state machine, protocol or concurrency in this diff)".

## Step 5: Run the lenses

Give every reviewer the absolute path of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-proof-gates.md` as `{prevention}`. Include the approved requirement references available in the PR or stage brief. Keep the assigned lens and diff scope.

**Existing owner checks.** Run this once, before the dispatch, at every tier. It reads the size gate's output (`{number}-gate.txt`, from Step 4) and runs
the checks for every diff with non-test source lines, a tiny one included:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/owner-checks.sh" run --repo "$(git rev-parse --show-toplevel)" --base "{base_ref}" --head "{head_sha}" \
  --gate "$R/{number}-gate.txt" --dir "$R" --number {number}
```

It prints `ran=no` for a test-only diff. Otherwise it runs two scripts:

1. `dup-index.sh` asks `sindri index duplicates --json` once and writes `{number}-duplicates.json`. Never retry it.
   Its `state` is one of four, with a `reason_code` when it isn't `ok`:
   - `ok`: an answer for this merge base and head, from an index that holds the merge base.
   - `stale`: an older index. The findings stand, and an empty list proves nothing.
   - `uncovered`: 0 symbols checked while source lines changed.
   - `unavailable`: no answer for this target.
2. `deps-check.sh` runs the repository's own dependency checker, the `check-deps` entry of the base's
   `.agentic-workflow/commands.json`, and writes `{number}-deps.json`: `pass`, `fail`, `absent` or `error`. It runs the
   base's code from an export of the base commit, and passes the PR's tree as data through `{head}`. It refuses an
   entry without `{head}` (`no-head-root`).

The dispositions come from this PR's review file: /addressReview's `rejected` outcome with a reason makes a duplicate
`intentional`, and `fixed` makes it `reuse`. Any other duplicate the index marks blocking stays `open`.

On any duplicate state but `ok`, the duplication lens searches siblings itself and writes the commands in
its `search` field. Step 7 turns the rest into findings. The bad case: a PR copies an existing price check into a new
module, and the review passes because the index was a week old.

**Dispatch in parallel** (tier: fast) one subagent per lens, per `_shared/parallel-dispatch.md`. The formal check
reviewer, when assigned, runs in the same batch at the `default` tier. Each brief is
[reviewer-prompt.md](reviewer-prompt.md) with these values filled in:

| Placeholder | Value |
|-------------|-------|
| `{number}`, `{title}` | From Step 2 |
| `{lens}`, `{focus}` | The lens name and its file's "Focus" line. For a `--lens` name with no file, that name twice |
| `{lens_files}` | The absolute path of `lenses/<lens>.md`. For `reviewer`: the paths of `logic-and-invariants.md`, `fault-handling.md`, `repo-standards.md` and `proof-and-performance.md`, plus `product-experience.md` when UI files changed. The duplication lens runs on its own |
| `{prevention}` | The absolute path of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-proof-gates.md`, the same for every lens |
| `{patch}`, `{diffstat}`, `{diff_index}` | The absolute paths from Step 3 |
| `{rules}`, `{learnings}` | `$AW_DIR/reviews/{number}-rules.md` and `{number}-learnings.txt` |
| `{evidence}` | The evidence paths from Step 3, or `none` |
| `{duplicates}` | For `duplication-and-simplification`: the absolute path of `{number}-duplicates.json` (`{number}-deps.json` sits beside it). Otherwise `none` |
| `{output}` | `$AW_DIR/reviews/{number}-lens-<lens>.json` |
| `{scope_note}` | On `incremental`: the `note` from Step 3, and "review only this diff; open the surrounding code for context". Otherwise empty |

Never paste the diff or the rules into a brief. Each child reads the files itself.

Each subagent answers with a verdict line, the output path and one count line. Check each output exists and is
non-empty (`parallel-dispatch.md` rules 3 and 4). A missing output is a named failure in the report.

## Step 6: Verify risky diffs

Only when the gate printed `risky=true`. After every lens has returned, **Spawn a subagent** (tier: strong) with
[verifier-prompt.md](verifier-prompt.md). Fill in `{lens_outputs}` with the lens JSON paths, `{risky_reasons}` from
the gate, `{reviewer_prompt}` with the absolute path of `reviewer-prompt.md`, `{output}` as
`$AW_DIR/reviews/{number}-verifier.json`, and the same file paths as Step 5.

The duplication lens's findings from the code index go to the verifier like any other finding. A gate finding (it has a
`gate` field; `_shared/review-proof-gates.md`) stands on a missing or contradicted
artifact, not a breaking input: the verifier keeps it when it can open the diff, PR body and evidence paths and confirm
the artifact is absent. A shape match that
isn't a real repeat gets dropped there.

The verifier drops each first-pass finding it can't back with a concrete breaking input or state. It also hunts for
missed bugs in the risky files. When `risky=false`, skip this step and say so in the report: "Verifier: skipped (not
risky)".

## Step 6.5: Sprawl & Duplication Gate

Mandatory whenever the gate's `lenses` names `duplication-and-simplification` (any non-test code change, tiny or not).
It is its own step, not one lens among several: its blocking findings count toward neither the 5-finding cap of a lens (`reviewer-prompt.md`) nor the
8-finding cap of Step 7, and the report always carries one line, `Sprawl & Duplication Gate: PASS` or
`Sprawl & Duplication Gate: BLOCKED`. A test-only, doc-only or data-only diff has nothing to repeat: print
`Sprawl & Duplication Gate: PASS (no code change)`.

The evidence has three parts. All three come from files and tools, not from a reading of the diff:

1. **The code index.** `{number}-duplicates.json` from Step 5 (`dup-index.sh`, which runs `sindri index duplicates`).
2. **Sindri context lookups.** For each helper, hook, query, component or block of constants the diff adds, the
   duplication lens asks Sindri what the repo already has: MCP `context_query` with the symbol's name and job in plain
   words, then `context_neighbors` on the best hit. Without MCP, `sindri context query "<words>" --json`. It
   also runs `rg` in the sibling folders and the shared packages. The lens writes each lookup in its `search` field.
3. **The diff itself,** for copies inside the diff.

Three classes of sprawl:

| Class | Severity | Slug (`gate: "sprawl"`) |
|-------|----------|-------------------------|
| A repo-wide duplicate: a new helper or block that repeats one the repo already exports. The fix is to call the existing shared module | `blocking` | `repeats-existing-helper` |
| Sibling or intra-diff copy-paste: a block pasted next to its twin, or twice in the diff. `blocking` with 2 or more copies, or when the copies already differ on an edge case. A single copy that agrees today is an `issue` | `blocking` or `issue` | `copies-sibling-code` |
| Needless indirection: a wrapper with one caller that adds nothing, a layer that only forwards, a second schema for a shape that has one | `issue`, `blocking` when it forks a schema or contract | none (no `gate` field) |

When the index and the lookups can't run, the gate says so. It never passes in silence:

- `dup-index.sh` state `ok`: the index answered for this merge base. An empty findings list is a real clean answer.
- State `stale`, `uncovered` or `unavailable` (`sindri` missing, the repo not indexed, 0 symbols checked): the lens must
  run its own search and write the commands in `search`. The report line then reads
  `Sprawl & Duplication Gate: PASS (own search: <reason_code>)` when the search found nothing, and
  `BLOCKED` when it found a class 1 or 2 finding. With no `search` field, Step 7 adds the blocking
  `duplicate-scan-<reason_code>` finding, and the gate is `BLOCKED` until a search exists.
- Sindri MCP and CLI both missing: say `context lookups: skipped (sindri unavailable)` in the line and rely on `rg`.

The gate is `BLOCKED` when the duplication lens's output file is missing, empty or not valid JSON: nothing was checked, so it never reads PASS. It is also `BLOCKED` when the merged findings hold any open `blocking` finding with `gate: "sprawl"`, any open
index duplicate (`from_index`, `open: true`), or a `duplicate-scan-*` finding. Otherwise it is `PASS`. An author's
`reuse` or `intentional` disposition (with a reason) closes an index duplicate (Step 5).

## Step 7: Merge the findings

First write the existing owner checks' findings as one more lens file, `{number}-lens-owner-checks.json`:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts/owner-checks.sh" findings --dir "$AW_DIR/reviews" --number {number}
```

It adds four kinds of finding. The verifier never sees them, so it never drops them:

- `duplicate-scan-<reason_code>`, blocking: the scan isn't `ok` and no lens file has a `search`.
- Each open duplicate, blocking, with `from_index`.
- `deps-check-failed`, blocking, with the checker's output.
- `deps-check-<reason_code>`, an issue: the dependency check didn't run.

Read the lens JSON files and, when present, the verifier's file. They are short: at most 5 findings per lens.

1. Apply the verifier's `verdicts`: drop each finding with `keep: false`, and set the severity it gives. Add its
   `issues`.
2. Merge duplicates. Two findings on the same `path` about the same problem become one. Keep the higher severity, the
   clearer body and the first lens's `id`. Add the other lens's reasoning in one sentence. A gate finding (it has a
   `gate` field) merges only with a finding of the same `gate`, never with a defect finding, and keeps its `gate`. A finding with
   `"from_index": true` came from the code index. When another lens reports the same duplicate, keep the index
   finding's `id`, location and existing-symbol pointer. Add the other lens's reasoning to it. A defect on the same
   `path:line` is another problem and stays its own finding.
3. Set each `id` with `finding-id.sh`. An id is `<file-slug>-<problem-slug>`, and the script owns the file part: a
   lens that reads `a.test.sh` as `a` on one run and as `a-test-sh` on the next would post the same finding twice.
   Run it once per finding that has a `path`, and store the line it prints as the `id`:

   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
   R="$AW_DIR/reviews"
   saved="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path == $p)
     | if .lens_id then "\(.id)=\(.lens_id)@\(if .line_gone then "-" else .line // "" end)" else .id // empty end' "$R/{number}.json" 2>/dev/null || true)"
   addressed="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path == $p and (.addressed == true or .stale == true)) | .id // empty' "$R/{number}.json" 2>/dev/null || true)"
   other="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path != $p) | .id // empty' "$R/{number}.json" 2>/dev/null || true)"
   from="$(jq -r '.commit_sha // empty' "$R/{number}.json" 2>/dev/null || true)"
   gate_ids="$(bash "$S/gate-slug.sh" ids)"
   bash "$S/finding-id.sh" id "<path>" "<the lens's id>" ${line:+--line "$line"} $saved --addressed $addressed --seen <id@line ...> --other $other $gate_ids <id ...> \
     --run <lens id@line ...> ${from:+--from "$from" --to "{head_sha}"}
   ```

   - The rule for the file part is in the script's header and nowhere else: `bash "$S/finding-id.sh" file-slug <path>` prints it
     (`a.test.sh` gives `a-test`, `.env.example` gives `env-example`). Never write the file part yourself.
   - The ids after the lens's id are the ones the state file already holds for that `path`. A finding saved with a
     `lens_id` goes in as `<id>=<lens_id>@<line>`. The script gives that id back to the finding with the same lens id,
     and never reads the id's text. A finding saved with `line_gone: true` goes in as `<id>=<lens_id>@-`. The script
     never gives that id to any finding, so a fixed finding that comes back gets a new id. Findings of one lens id pair with its saved entries at the lines the diff since the
     saved run moved them to. So a fix commit that moves lines keeps each id, also with a new finding beside them. A finding from an older file has no `lens_id` and goes in as its bare id. The script prints it as it is when its text names the same problem, whatever file part it has. In
     both cases the script keeps the old id and never renames it, and Step 8 matches it.
   - `--addressed` lists the saved ids of that `path` with `addressed: true`. Keep the word in the call when the list
     is empty. The list holds every outcome: `fixed`, `rejected`, `answered` and `n/a`. The line of such a finding often
     stays as it was, because the fix changed other lines or nothing changed. The script gives such an id only to a
     finding on that exact line. A live or new finding 1 to 3 lines away gets its own id, and `postReview` posts it.
     So `postReview` posts a rejected finding a second time when a lens flags it 1 line away. That is the choice: the old
     id could hide a live finding behind its `addressed` flag.
   - `--addressed` also lists the ids with `stale: true`. Step 8 sets that flag on an open finding that a `full` run did
     not find again. Most of them were fixed by hand. Such an id goes back only to a finding on its exact line. It then
     keeps its thread, and a new finding next to it gets its own id.
   - Store the lens's id you passed to the script as the finding's `lens_id`. A merged finding keeps the `lens_id` of
     the lens whose `id` it kept.
   - After `--seen`, add each id the script printed earlier in this run for the same `path`, as `<id>@<line>` with
     the line of its finding. Two lenses that name one finding on one line two ways then get one id. Merge two
     findings on one `path` that got the same id, by the rule of item 2.
   - Set `line` to the finding's line. A finding with no line passes no `--line`.
   - After `--run`, pass each finding of this run on the same `path` as `<lens id>@<line>`, this finding included.
     A finding with no line goes in as `<lens id>@`. Pass the same list on every call for that `path`.
   - When the saved file exists, pass `--from` with its `commit_sha` and `--to {head_sha}` on every call. The script
     then moves each saved line through the diff between the two commits. So a fix on one finding's line never hands
     that finding's id to the finding below it.
   - After `--other`, pass the ids that belong to another `path`: `$other` from the state file, then each id the
     script printed earlier in this run for another `path`. Two files with one base name (`src/a/index.ts`,
     `src/b/index.ts`) have one file slug. The second file's finding then gets its folder in front
     (`b-index-missing-null-check`), so the review file keeps both findings and Step 8 never writes one over the other.
   - `$gate_ids` holds every id a gate finding with no `path` can get (`perf-no-baseline`). Pass it after `--other`
     on every call, also when this run has no such finding. A finding on `src/bench/perf.cs` then gets
     `bench-perf-no-baseline`, never the id and the evidence file of the path-less `perf-no-baseline`. One old case
     stays: an older review file can already hold `perf-no-baseline` for `src/bench/perf.cs`. The script never renames
     a saved id, so on that PR the two findings can still share an id.
   - First drop a line number or a sha from the problem part of the lens's id.
   - A finding with `path: null` has no file part: keep the lens's id, in kebab-case.
   - A gate finding (it has a `gate` field) takes its problem part from the gate's fixed list, so a reworded claim
     keeps its id: `bash "$S/gate-slug.sh" check <gate> <the lens's problem part>`. Cut the file part off the lens's
     id first: pass `no-real-run`, not `rule-no-real-run`. Exit 1 prints the gate's slugs:
     pick the one that names the finding and use it as the lens's id. With a `path`, pass that slug to
     `finding-id.sh` like any lens id. With `path: null`, the id is the line `bash "$S/gate-slug.sh" id <gate> <slug>`
     prints (`proof-no-real-run`, `perf-no-baseline`): the gate prefix keeps two path-less gate findings apart, so
     they never share an evidence file. An open gate finding saved with a slug that is not on the list
     (`rule-no-real-artifact-run`) gets its new id once, and `postReview` posts it a second time. A `from_index`
     finding is the exception below.
   - When `{number}.json` exists, check the near pairs once the calls for every finding on a `path` are done. The
     author can have fixed a saved finding by hand, in another file. Its entry is still open, so a new finding up to 3
     lines away gets its id. Pass the ids the script printed for that `path`, each with the line of its finding
     (`<id>@` for none):
     ```bash
     source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
     S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
     R="$AW_DIR/reviews"
     bash "$S/near-pairs.sh" "$R/{number}.json" "{head_sha}" "<path>" <id@line ...>
     ```
     It prints one JSON line per open saved finding whose id went to a finding on another line, with the saved
     `summary` and `body`. No output: go on. Otherwise compare each saved text with the new finding's title and body:
     - **The same problem:** keep the id. When in doubt, it is the same problem if the saved text names the same symbol
       or statement as the new one, and a different problem if not.
     - **A different problem:** the finding needs another id. Compare every pair first. Then run `finding-id.sh`
       once more for that finding only. Every other id of the first pass stays, because a second run of the whole
       `path` can move an id that was right. It is the call above with two changes:
       1. Take each saved id that you called a different problem out of the pairing. It goes in as `<id>=<lens_id>@-`,
          so no finding gets it. Run these lines after `saved=`. Keep each `(`: bash 3.2 on macOS
          needs it there:
          ```bash
          fixed=" <the saved ids of the different problems> "
          saved="$(for e in $saved; do case "$fixed" in (*" ${e%%=*} "*) echo "${e%@*}@-" ;; (*) echo "$e" ;; esac; done)"
          ```
       2. After `--seen`, pass each id that stays and each new id, as `<id>@<line>`. So two different findings get two
          new ids.

       When the new answer is an id that is already in `--seen`, stop: the two findings sit on one line, so merge them
       by item 2. Don't run `near-pairs.sh` on that answer, because the same call prints it every time.

       Any other answer: run `near-pairs.sh` on it alone. No output, or the same problem: done. If that saved id is
       a different problem too, add it to `fixed` and make the call again. Each repeat takes one more saved id out, so
       the calls end.

     On exit 2, keep the ids you have and quote the line it printed in the report.
   - A gate finding with a `path` then gets its closed id back. A fix often edits the flagged line, and `finding-id.sh`
     gives the finding a new id then, so Step 8 rule 4 would find no closed entry for it. When `{number}.json` exists,
     first finish the calls above for every finding on that `path`. Then run this once per gate and slug, with those
     findings' ids in line order, each with its line (`<id>@` for none), and store the ids it prints, in the same order:
     ```bash
     source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
     S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
     R="$AW_DIR/reviews"
     bash "$S/gate-reopen.sh" --ids "$R/{number}.json" "{head_sha}" "<path>" <gate> <slug> <id@line ...>
     ```
     An id the file already holds stays. While the closed entry says `keep`, only a finding inside the lines that
     replaced the entry's own line gets the closed id. A finding anywhere else in the file keeps its new id and stays
     live, and so does one the script can't place. On `reopen` a new finding takes the closed entry of the same path,
     gate and slug on any line, because it is live either way. On exit 2 keep the ids you passed.
   - A `from_index` finding keeps the index's `dup-<new>-matches-<existing>` id as it is, so re-runs match it. Don't
     run the script on it.
4. Sort by severity (`blocking`, `issue`, `suggestion`, `nit`), and at one severity put a defect finding before a
   gate finding (one with a `gate` field). Keep the first **8**, so the cap cuts gate findings before defects. Count the rest as `cut` for the
   report. The cap never cuts a `blocking` sprawl finding (`gate: "sprawl"`, `from_index`, or `duplicate-scan-*`): keep
   those on top of the 8, so the Sprawl & Duplication Gate is never squeezed out. Set the gate's line for Step 9 from them.
5. Set `source: "review"`, `addressed: false`, `posted_comment_id: null` and `thread_id: null` on each new finding.
6. Keep a rule conflict as its own finding. A `suggestion` whose `summary` starts with `[rule-conflict]` keeps that tag
   and the rule's `path:line` through every merge (`reviewer-prompt.md` "Precedence when rules and practice disagree").
   Merge it with no other finding, and never fold it into the body of the finding it explains.

### Sub-skill dispatch

1. Find findings with `investigation_needed: true`.
2. Rank them: severity first (`blocking` before `issue`), then the longer error trace, then the lowest `id`
   (lexicographic). Take up to **3**.
3. **Ask the user:**
   > "Found {N} blocking bug(s) with error traces. Run rootCause on the top {min(N,3)}? (yes/no)"
4. If yes: **Dispatch in parallel** up to 3 rootCause runs. Each is **Invoke skill `rootCause`** (args:
   `"<investigation_error value>"`) for one finding.
   - Attach each investigation file path to its finding in the state file under `"investigation"`.
   - If a rootCause returns `scope-breach`, note it in the state file and go on. It does not block the review.
5. If no, or no finding has `investigation_needed`, skip this and write the state file.

## Step 8: Write the state file

Write `$AW_DIR/reviews/{number}.json` in full. Other skills read it: keep every field name below. Each field's meaning,
writer and readers: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-file.md`.

```json
{
  "pr": {
    "number": 14,
    "title": "Email members whose loans are due soon",
    "branch": "feat/due-soon-reminders",
    "owner": "toolshed",
    "repo": "loan-desk",
    "url": "https://github.com/toolshed/loan-desk/pull/14"
  },
  "commit_sha": "<head sha>",
  "last_reviewed_sha": "<head sha>",
  "reviewed_diff_id": "<diff_id from prepare-diff.sh>",
  "risky": true,
  "review_run": 1,
  "previous_run_finding_count": null,
  "lenses": ["reviewer", "verifier"],
  "reviewed_at": "<ISO timestamp>",
  "posted": false,
  "posted_at": null,
  "reviewers": [
    {
      "agent": "reviewer",
      "focus": "tiny diff: logic, fault handling, repo standards",
      "summary": "Two findings in the reminder window and the email lookup.",
      "issues": [
        {
          "id": "reminders-due-soon-drops-last-day",
          "lens_id": "due-soon-drops-last-day",
          "severity": "blocking",
          "path": "src/reminders.py",
          "line": 11,
          "summary": "due_soon drops loans due on the last day of the window",
          "body": "**[blocking] due_soon drops loans due on the last day of the window**\n\n...",
          "type": "inline",
          "source": "review",
          "addressed": false,
          "posted_comment_id": null,
          "thread_id": null
        }
      ]
    }
  ]
}
```

- `lenses` lists every subagent that ran: lens names, `formal-check` and `verifier`.
- Each `reviewers[]` entry is one lens. A merged finding sits under the lens whose `id` it kept.
- An older file may carry `diff_position` in place of `line`; leave it there.

**Re-runs.** When the file exists, set `review_run` to the old value + 1 and `previous_run_finding_count` to the old
total finding count. Then carry old findings over:

1. `unchanged`: keep every old finding as it is. Update `commit_sha`, `last_reviewed_sha` and `reviewed_at` only.
2. `incremental`: keep every old finding. A new finding with an old `id` replaces its text, severity, `line` and
   `lens_id`, and drops `line_gone` and `stale`: it has a live line again. It takes the new finding's `gate`. It keeps `addressed`, `posted_comment_id`,
   `thread_id`, `fix_commit`, `closed_head_sha`, `evidence`, `outcome`, `rejected_reason`, `reply_body`, `replied_at` and
   `reopened_at`.
3. `full`: keep an old finding only when it is `addressed`, or has a `posted_comment_id`, `thread_id` or `fix_commit`.
   Matching ids merge as in 2.
4. A closed gate finding raised again is the one exception to "keeps `addressed`" in 2 and 3
   (`_shared/review-proof-gates.md`, "Closed gate findings"). It is a new finding with a `gate` field whose old entry
   has `addressed: true`, with any `outcome`: `fixed`, `rejected` or `n/a`. A script decides, the same way in every
   mode. Run it on the old file, before you write the new one:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
   bash "$S/gate-reopen.sh" "$AW_DIR/reviews/{number}.json" "{head_sha}"   # <id><TAB>keep|reopen<TAB><reason>
   ```
   - `keep`: the code is the same since the close. The finding keeps its close.
   - `reopen`: the code changed since the close, or the script could not compare it. Set `addressed: false` and drop
     `outcome`, `rejected_reason`, `reply_body`, `replied_at`, `evidence`, `closed_head_sha`, `addressed_at` and
     `addressed_by`, so `/addressReview` takes it up again. Keep `fix_commit`: it names the commit of the fix when the
     new run changes no code. With none, `/addressReview` closes the finding on its new evidence alone. Print the reason in the report.
     Set `reopened_at` to the time now (`date -u +%Y-%m-%dT%H:%M:%SZ`). `/postReview` then posts the finding again: the
     thread of its old comment is resolved.
   - Exit 2 is no decision. Treat each closed gate finding raised again as `reopen`, and quote the line the script
     printed in the report.

   An ordinary finding never reopens this way: a fixed one that comes back gets a new id in Step 7.

Carried findings go under a reviewer entry with `agent: "earlier-runs"`, unless a new finding with the same `id`
replaced them.

In `full` mode the lenses read every line again. So a carried finding with a `path` and `addressed: false` whose `id`
no finding of this run has after Step 7 gets `stale: true`. An `id` that went to a finding the cap of 8 cut is not stale.
The entry stays open, and `/addressReview` still lists it. A `source: github` entry never gets the flag.

Set no flag on this run when a lens may have raised the finding and did not read the code this time. That is so when a
lens output is missing, or when a lens in the old file's `lenses` did not run now, such as a `--lens` name. `verifier`
doesn't count. `incremental` and `unchanged` never set the flag, and they keep one that is there.

Before you save, move the `line` of each old finding that no new finding replaced to the new head, in all three
modes. Skip a finding with no `path` or no line. An empty answer means the fix removed or changed that line: save
`line: null` and `line_gone: true`. Keep `line_gone` on later runs until a new finding takes its id. Step 7 then never gives its id to another
finding. Only a closed gate finding raised again takes it back, and only when `gate-reopen.sh` says `reopen`. A real no-line finding has `line: null` and no `line_gone`. Then every saved line is a line at the saved `commit_sha`, and the next run's diff moves it right:

```bash
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
line="$(bash "$S/finding-id.sh" map "<path>" "<line>" --from "<old commit_sha>" --to "{head_sha}")"
```

## Step 8.5: Record the receipt

A receipt tells Sindri's readiness decision that a reviewer session reviewed this exact diff (issue 5222). Only a reviewer
session Sindri launched may write one: Sindri sets `AW_SINDRI_LAUNCH` for it and checks the launch. Sindri reads the
head, base, merge base and diff from the forge itself. Nothing in this run's files goes into the receipt.

```bash
if [ -n "${AW_SINDRI_LAUNCH:-}" ]; then
  sindri review receipt write "{url}" || echo "receipt: not written (sindri refused it; the line above says why)"
else
  echo "receipt: not written (not a Sindri-launched reviewer)"
fi
```

A refused or skipped receipt never fails the review. Put the line it printed in the report.

## Step 9: Report to the user

```
Review complete for PR #{number}: "{title}"
Findings saved to $AW_DIR/reviews/{number}.json
Run #{review_run} (previous run findings: {previous_run_finding_count}), diff: {mode} ({note})
Size gate: {tier}, {changed_lines} changed lines in {files} files, risky: {risky} ({risky_reasons})
Lenses: {lenses, comma-joined}
Sprawl & Duplication Gate: PASS | PASS (own search: {reason_code}) | PASS (no code change) | BLOCKED ({n} blocking: {ids})
Duplicates: code index at {index_commit}, {checked} checked, {findings} found, {open_blocking} open | own search ({reason_code}) | not run (test-only diff)
Dependencies: {deps state} ({reason_code})
Verifier: kept {K} of {N}, dropped {D}, {M} new | skipped (not risky)
Receipt: recorded at {head_sha short} (authors unverified) | already recorded | not written ({reason})
Formal check: <one line>

Findings ({count}, {cut} cut by the cap of 8):
  [blocking] reminders-due-soon-drops-last-day: due_soon drops loans due on the last day of the window
  [issue] members-reminder-address-null-email: reminder_address crashes on a member with no email

Run /postReview to publish comments to GitHub.
Run /addressReview to start implementing fixes.
```

Print each finding as one line, exactly `[<severity>] <id>: <summary>`, in the sorted order. Never reword it into
prose, a heading or a bold label such as `**Finding (1, blocking):**`. A `[rule-conflict]` finding prints as
`[suggestion] <id>: [rule-conflict] <path:line> ...`, the tag and the rule's `path:line` kept.

On `unchanged`, the report says "Diff unchanged since run {n} (same patch-id): no reviewer ran." and lists the kept
findings.

## Next steps

- `/postReview`: publish the findings to GitHub as batched comments
- `/addressReview`: fix the findings in parallel; it also records `CAUGHT` and `FALSE_POSITIVE` lines in `learnings.md`
- `/rootCause`: investigate a specific blocking bug from the review

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/review-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=review`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`review`), `artifacts` (absolute paths: the review state file `$AW_DIR/reviews/<pr>.json`), `summary` (one line),
plus `pr` (PR number); `findings` (count of findings in the state file after the merge and the cap); `blocking` (count of blocking findings); `verdict` (`PASS` when `blocking` is 0, else `NEEDS_CHANGES`); `review_file` (absolute path of `$AW_DIR/reviews/<pr>.json`, the same file as in `artifacts`).

```aw-result
{
  "skill": "review",
  "pr": 412,
  "findings": 5,
  "blocking": 1,
  "verdict": "NEEDS_CHANGES",
  "review_file": "/home/u/.agentic-workflow/acme-api/reviews/412.json",
  "artifacts": ["/home/u/.agentic-workflow/acme-api/reviews/412.json"],
  "summary": "5 findings, 1 blocking: JWT audience never checked."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
