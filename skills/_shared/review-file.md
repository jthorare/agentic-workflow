# Review file and learnings log (shared)

The field contract for two files that the review skills share:

- `$AW_DIR/reviews/{number}.json`: the saved review of one PR. This page calls it the review file.
- `$AW_DIR/reviews/learnings.md`: one line per finding that turned out right or wrong.

Referenced via: SHARED_DIR pattern (CD2). `$AW_DIR` comes from `repo-slug.sh`.

Applies to: `review`, `postReview`, `addressReview`, `prChampion`.

Keep every field name on this page. A skill that adds a field adds its row here in the same PR. Every other file under
`$AW_DIR/reviews/` (the patch, the lens outputs, the work list) belongs to the skill that writes it and has no field
contract. The table under [Scratch files](#scratch-files-in-aw_dirreviews) fixes its name.

## Who does what

| Skill | Review file | `learnings.md` |
|-------|-------------|----------------|
| `review` | Writes the whole file. A later run reads the old file first and carries findings over | Reads the last 30 lines. Never writes |
| `postReview` | Reads the findings. Writes `posted`, `posted_at`, `posted_comment_id` and `thread_id` | Does not use it |
| `addressReview` | Reads the open findings. Writes each item's result and adds the GitHub items. Creates the file when none exists | Appends lines. Never reads |
| `prChampion` | Reads no field and writes none. It runs `review` and `addressReview` in subagents, and gets back the file's path and the count per severity | Does not use it |

## Top-level fields

| Field | Value | Written by | Read by |
|-------|-------|------------|---------|
| `pr` | An object: `number`, `title`, `branch`, `owner`, `repo`, `url` | `review`; `addressReview` when it creates the file | `postReview` reads `pr.owner` and `pr.repo` |
| `commit_sha` | The head sha of the last review run | `review` | `postReview`, only when `last_reviewed_sha` is missing (an older file) |
| `last_reviewed_sha` | The head sha this run reviewed | `review` | `review` (the next run's incremental check); `postReview` (the commit the GitHub review points at) |
| `reviewed_diff_id` | `git patch-id --stable` of the reviewable diff. Lockfiles, snapshots and generated files are left out | `review` | `review` (the next run: the same id means a pure rebase) |
| `risky` | `true` or `false`, from the size and surface gate | `review` | No skill. It records why the verifier ran |
| `review_run` | 1 on the first run, then the old value + 1 | `review` | `review` |
| `previous_run_finding_count` | The old file's total finding count, or `null` on the first run | `review` | No skill. It is in the report |
| `lenses` | Every subagent that ran: lens names, `formal-check` and `verifier` | `review` | No skill |
| `reviewed_at` | ISO timestamp of the review run. `null` in a file that `addressReview` created | `review`; `addressReview` | No skill |
| `posted` | `false` until `postReview` posts once, then `true` | `review` and `addressReview` write `false`; `postReview` writes `true` | No skill branches on it. `postReview` skips by finding, not by this flag |
| `posted_at` | ISO timestamp of the last post, or `null` | `review` writes `null`; `postReview` | `postReview` (a finding with `reopened_at` goes up again only when the last post is older) |
| `human_comments_fetched_at` | Time of the last read of the PR's top-level comments | `addressReview` | `addressReview` (the next run reads only newer comments) |
| `last_addressed_at` | Time of the last `addressReview` run | `addressReview` | No skill |
| `reviewers` | A list with one entry per lens, below | `review`; `addressReview` adds the `github` entry | all three |

## `reviewers[]` entries

| Field | Value | Written by | Read by |
|-------|-------|------------|---------|
| `agent` | The lens name. No lens uses the names `earlier-runs` and `github` | `review`; `addressReview` for `github` | `postReview` (the Lens column of the review body) |
| `focus` | One line: what the lens looked for | `review`; `addressReview` for `github` | No skill |
| `summary` | Two sentences from the lens. The `github` entry has none | `review` | No skill |
| `issues` | The findings, below | `review`; `addressReview` | all three |

- A finding that two lenses raised sits under the lens whose `id` it kept.
- `earlier-runs` holds findings that `review` carried over from an older run, when no new finding replaced them.
- `github` holds the PR threads and top-level comments that `addressReview` read from GitHub.

## `issues[]` entries

`review` writes each field for a `source: review` finding. `addressReview` writes it for a `source: github` entry. The
"Written by" column names any other writer.

| Field | Value | Written by | Read by |
|-------|-------|------------|---------|
| `id` | Stable kebab-case `<file-slug>-<problem-slug>`. A second file with the same base name has its folder in front: `<folder-slug>-<file-slug>-<problem-slug>`. No line numbers, no shas. The same finding keeps its id across runs. `skills/review/scripts/finding-id.sh` owns the file part: it computes the slug from `path`, and nothing else writes it | `review`; `addressReview` | `review` (matches findings across runs); `postReview` (skips a posted id, writes the markers); `addressReview` (the work list, the learnings line) |
| `lens_id` | The lens's id as `review` passed it to `finding-id.sh`, before the script set the file part. Absent on a `source: github` entry and in a file written before #5134 | `review` | `review` (the next run passes `<id>=<lens_id>@<line>` to `finding-id.sh`, which matches a finding by path and lens id, not by the text of the id) |
| `severity` | `blocking`, `issue`, `suggestion` or `nit` | `review` | `postReview` (the order, the `REQUEST_CHANGES` event); `addressReview` (the default run takes `blocking` and `issue`) |
| `path` | The changed file, or `null` for a finding with no single line | `review`; `addressReview` | `postReview`; `addressReview` |
| `line` | The line number in the new version of the file (GitHub `side: RIGHT`). `null` when `path` is `null` | `review`; `addressReview` | `postReview` (places the comment); `addressReview` |
| `summary` | One line | `review` | `postReview`; `addressReview` |
| `body` | The full markdown comment. `postReview` posts it as written | `review`; `addressReview` | `postReview`; `addressReview` |
| `type` | `inline` (a path and a line) or `general` | `review`; `addressReview` | `postReview` |
| `addressed` | `false` until the finding has a verified fix, an answer or a rejection | `review` writes `false`; `addressReview` writes `true` | `postReview` (never posts an addressed finding); `addressReview` (takes `false`; `true` with an open thread goes by its Step 4.3); `review` (a full re-run keeps an addressed finding) |
| `posted_comment_id` | The REST id of the finding's GitHub comment, or `null` | `review` writes `null`; `postReview` after it posts; `addressReview` for a `github` entry | `postReview` (never posts it twice, except after a reopen: `reopened_at`); `addressReview` (the reply); `review` (a full re-run keeps a posted finding) |
| `thread_id` | The GraphQL node id of the review thread, or `null` | `review` writes `null`; `postReview` after it posts; `addressReview` for every GitHub thread it reads | `addressReview` (the resolve); `review` (as for `posted_comment_id`) |
| `source` | `review` (a local `review` finding) or `github` (a thread or comment read from the PR) | `review`; `addressReview` | `addressReview` (only `review` findings get a learnings line) |
| `author` | The GitHub login, for `source: github`. Absent for `source: review` | `addressReview` | `addressReview` |

Optional fields, present only when their writer had a reason:

| Field | Value | Written by | Read by |
|-------|-------|------------|---------|
| `stale` | `true` on an open finding that the last `full` review run did not find again. Most of them were fixed by hand. The finding keeps `addressed: false`: it is still open, and it shows as open. Absent on every other finding and in a file older than this field. An `incremental` run never sets it, and neither does a `full` run that misses a lens output or a lens of the run before. A `source: github` entry never has it | `review` (a later finding that gets the `id` drops it) | `review` (passes the id to `finding-id.sh` in `--addressed`, so only a finding on the exact line gets it back). `postReview` and `addressReview` don't read it |
| `investigation_needed`, `investigation_error` | `true` and the error text, on a blocking finding with an error message or a stack trace | a `review` lens | `review` (offers a `rootCause` run) |
| `investigation` | The path of the `rootCause` investigation file | `review` | No skill |
| `gate` | `proof`, `regression`, `sprawl` or `performance` on a gate finding (`_shared/review-proof-gates.md`). Absent on every other finding, whatever its title says. A file older than this field has none: there a finding of the `proof-and-performance` lens counts as a gate item, and so does a carried one whose text says "performance gate", "regression gate" or "proof gate" | a `review` lens | `review` (the merge, the cap order and the id's fixed problem slug); `addressReview` (`scripts/gate-items.sh` lists gate items by it) |
| `from_index` | `true` on a duplicate that came from the code index | a `review` lens | `review` (the merge keeps this finding's `id` and location) |
| `addressed_at`, `addressed_by` | The time, and the module whose implementer did the work | `addressReview` | No skill |
| `fix_commit` | The sha of the fix. `null` for an answer, for a proof gate finding that closed on its evidence alone, and under `AW_GIT_MODE=readonly`. A gate finding that `review` reopened keeps it | `addressReview` | `addressReview` (the reply on a still-open thread whose finding has a fix, and the commit of an item with nothing new to commit); `review` (`gate-reopen.sh`, for an entry with no `closed_head_sha`) |
| `closed_head_sha` | The newest commit that `addressReview`'s checkout and the PR shared when a proof gate finding closed, read after the push (`gate-close.sh head`). After a push that landed, that is the PR's head. Absent for other findings, under `AW_GIT_MODE=readonly` and in a file older than this field | `addressReview` | `addressReview` (`gate-items.sh --evidence-only`: a `fixed` gate finding with this field and no `fix_commit` closed on evidence, and one without it is a `readonly` leftover); `review` (`gate-reopen.sh`: a closed gate finding reopens only when its code changed since this sha; `_shared/review-proof-gates.md`, "Closed gate findings") |
| `evidence` | Path of the evidence file for a proof gate item (`_shared/review-proof-gates.md`): backtest output, regression diff, dedupe search or the measurement of the new path. An absolute path. It is the implementer's `<id>.md`, never the baseline file `<id>-baseline.md`. Absent for other findings, and for a gate item closed as `rejected` or `n/a` | `addressReview` | `addressReview` (the reply); `review` (the `CLOSED_GATE` line its lenses read) |
| `outcome` | The result of an addressed item: `fixed`, `answered`, `rejected` or `n/a` (a proof gate that does not apply) | `addressReview` | `review` (a gate finding closed with any of `fixed`, `rejected` or `n/a` stays closed until its code changes; `_shared/review-proof-gates.md`, "Closed gate findings") |
| `reopened_at` | The time `review` reopened a closed gate finding, as `date -u +%Y-%m-%dT%H:%M:%SZ` prints it. It stays after the next close, and the next reopen writes over it | `review` | `postReview` (posts the finding again when no review that lists its `id` is newer, and neither is `posted_at`) |
| `reply_body` | The reply text of an `answered`, `rejected` or `n/a` item, and of a proof gate finding that closed on its evidence alone | `addressReview` | `addressReview` (posts it when `replied_at` is unset) |
| `replied_at` | The time the reply went out on GitHub. A `readonly` run never writes it, and neither does a failed reply call. A missing value means the reply may not be on GitHub | `addressReview` | `addressReview` (an `answered` or `rejected` thread is `resolve_only` only with this field) |
| `rejected_reason` | Why a rejected finding was wrong | `addressReview` | No skill |
| `unresolved_reason` | Why an item is still open. The item keeps `addressed: false`, except after a failed reply call: then it keeps `addressed: true` and its thread stays open for the next run's reply | `addressReview` | No skill |

## Rules for readers

1. **Reply and resolve.** `addressReview` replies on GitHub only when `posted_comment_id` is non-null. It resolves a thread
   only when `thread_id` is non-null. A finding with both ids `null` changes only in the review file.
2. **Old files with `diff_position`.** `line` replaced `diff_position`, and no skill writes `diff_position` now. A reader
   still accepts an old file that has only `diff_position`:
   - `review` leaves the field where it is.
   - `postReview` posts the comment with GitHub's older `position` field.
   - `addressReview` keeps the path and treats the line as unknown.
3. **Missing `source`.** An entry without `source` is a `source: review` finding.
4. **Old `type`.** `postReview` reads the old value `top-level` as `general`, and a missing `type` as `inline`.
5. **No `id`.** `postReview` then uses `path`, `line` and `summary` together as the finding's key.
6. **The same `id` under two lenses** is one finding. `postReview` posts it once and writes both ids to every copy.

## Ids that are not `<file-slug>-<problem-slug>`

| Shape | Where it comes from |
|-------|---------------------|
| `dup-<new>-matches-<existing>` | The code index's duplicate check. `review` keeps it as it is, so a re-run matches it |
| `gh-thread-<comment id>` | `addressReview`, for a GitHub review thread. The number is the REST id of the thread's first comment |
| `gh-comment-<comment id>` | `addressReview`, for a top-level PR comment |

A GitHub thread that matches a local finding by `thread_id` or `posted_comment_id` is the same item. It keeps the local
`id` and stays under its lens.

## What a `review` re-run keeps

`review` writes the file in full on every run. These fields of an old finding survive: `addressed`,
`posted_comment_id`, `thread_id`, `fix_commit`, `closed_head_sha`, `evidence`, `outcome`, `rejected_reason`, `reply_body`, `replied_at` and `reopened_at`. Without
`rejected_reason`, `reply_body` and `replied_at`, a rejection that only got printed would be replied to as ``Not changed:`` with no reason. A new finding with an old `id` replaces the text, the severity, the `line` and the `lens_id`, and drops `line_gone` and `stale`:
it has a live line again.

A closed gate finding is the exception. When `gate-reopen.sh` prints `reopen` and a lens raises the finding again, it
keeps only `posted_comment_id`, `thread_id` and `fix_commit` of these fields, `addressed` is `false` and `reopened_at` is new
(`_shared/review-proof-gates.md`, "Closed gate findings").

- Diff unchanged: every old finding stays as it is, `stale` too.
- New commits: every old finding stays, and so does its `stale` flag.
- A full review: an old finding stays only when it is `addressed`, or has a `posted_comment_id`, a `thread_id` or a
  `fix_commit`. It gets `stale: true` when it is still open and no finding of the run has its `id`. The run sets no flag when a lens
  output is missing, or when a lens in the old file's `lenses` did not run. A `source: github` entry never gets one.

On the first run after a fix by hand, the old entry has no flag yet, and a new finding near it can get its `id`.
`near-pairs.sh` prints such pairs, and `review` compares the texts. For a different problem it runs `finding-id.sh`
once more for that finding only, with the old entry as `<id>=<lens_id>@-`. Every other finding keeps its `id`.
When the new answer is a saved finding with a different problem too, `review` takes that entry out and makes the call
again. An answer that is already in `--seen` ends it: `review` merges the two findings.

## `$AW_DIR/reviews/learnings.md`

Append-only. `addressReview` writes it. `review` copies the last 30 lines to `$AW_DIR/reviews/{number}-learnings.txt`, adds one `CLOSED_GATE` line per closed gate finding of this PR's review file (`- CLOSED_GATE <id> <path>:<line> — <gate> gate, closed as <outcome> on this PR; evidence: <file or none>; <keep or reopen>: <reason>`, from `gate-reopen.sh --lines`; never written to `learnings.md`)
and gives that path to its lenses. A lens does not repeat a finding shape that a `FALSE_POSITIVE` line rejects.

One line per outcome, only for `source: review` findings:

```
- 2026-12-15 CAUGHT <finding-id> <path> — <one line: what the bug was>
- 2026-12-15 FALSE_POSITIVE <finding-id> <path> — <one line: the technical reason it was wrong>
```

- A `fixed` finding writes `CAUGHT`.
- A `rejected` finding writes `FALSE_POSITIVE`.
- Never write a line for a skipped or ignored finding. An `unresolved` or `answered` item writes nothing either.
- A `source: github` item never writes a line.
- An item that was `addressed: true` when the run began never writes a second line.

## Scratch files in `$AW_DIR/reviews/`

One writer per file name. No skill writes a file that another skill's row names. A skill that adds a scratch file adds
its row here in the same PR. `{n}` is the PR number.

| File | Writer | Shape |
|------|--------|-------|
| `{n}.patch` | `review` | Unified diff this run reviews. Generated files, lockfiles and snapshots are left out, except in the raw `gh pr diff` fallback `review` writes when `git fetch` can't get the head commit |
| `{n}-diffstat.txt` | `review` | `git diff --numstat` of the same diff: added lines, deleted lines and path, tab-separated. In the raw `gh pr diff` fallback: one bare path per line, and `size-gate.sh` counts its lines from the patch |
| `{n}-files.txt` | `review` | `git diff --name-status` of the same diff: one line per file, a status letter, a tab and the path. The fallback writes `M` for every path |
| `{n}-diff-index.txt` | `review` | Per file: path, first line and last line of its section in `{n}.patch`, tab-separated. Not written in the raw `gh pr diff` fallback |
| `{n}-rules.md` | `review` | The house rules for the changed files, read from the base ref, with numbered lines |
| `{n}-learnings.txt` | `review` | The last 30 lines of `learnings.md`, then one `CLOSED_GATE` line per closed gate finding of `{n}.json`. Empty when there is neither |
| `{n}-duplicates.json` | `review` | The code index's duplicate candidates, for the `duplication-and-simplification` lens |
| `{n}-lens-<lens>.json` | a `review` lens | One lens's findings: a `reviewers[]` entry |
| `{n}-verifier.json` | the `review` verifier | The verifier's verdict per finding |
| `{n}.pr.json` | `postReview` | `gh pr view --json number,title,url,headRefOid,baseRefName,author,reviews` |
| `{n}.diff` | `postReview` | Raw diff of the reviewed commit, unfiltered |
| `{n}.hunks.tsv` | `postReview` | The diff's hunks per file, from `post-review.sh hunks` |
| `{n}.post.json` | `postReview` | The body of the review POST |
| `{n}.plan.json` | `postReview` | The plan from `post-review.sh build`: which finding goes inline and which goes in the body |
| `{n}.response.json` | `postReview` | GitHub's answer to the POST. It holds the review `id` |
| `{n}.post-comments.json` | `postReview` | REST review comments of the posted review: one or more arrays, as `--paginate` prints them |
| `{n}.post-threads.json` | `postReview` | Raw GraphQL `reviewThreads` pages: one or more `{data: ...}` documents |
| `{n}.address-threads.json` | `addressReview` | One flat array of work items, one per unresolved thread, with `gh-thread-<id>` ids |
| `{n}.address-comments.json` | `addressReview` | One flat array of work items, one per top-level PR comment newer than the cursor, with `gh-comment-<id>` ids |
| `{n}.address.patch` | `addressReview` | Raw `gh pr diff`, unfiltered. Written only when triage runs in a subagent |
| `{n}-worklist.json` | `addressReview` | The merged work list with each item's full `body` |
| `{n}-triage.json` | the `addressReview` triage subagent | An array of groups, one per module |
| `{n}-result-<module-slug>.json` | an `addressReview` implementer | One group's result per item |
| `{n}-result-orchestrator.json` | `addressReview` | The same shape, for the gate items `addressReview` gave `n/a` itself. Each run deletes the old one before it writes |
| `{n}-verify.md` | the `addressReview` verify subagent | The full test and flow output |

`prChampion` writes under `$AW_DIR/pr-champion/`, never here.
