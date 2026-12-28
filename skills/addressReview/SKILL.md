---
name: addressReview
description: "Use when a PR already has review findings or reviewer comments and you want the code changed to resolve them, blocking ones first, and again as more comments arrive. Reads the PR's open GitHub review threads (humans and review bots) plus any saved review file, fixes in parallel, replies and resolves each thread. Not for running a review (review) or publishing one (postReview)."
argument-hint: "[pr-number-or-url] [--all] [--plan: print the work list and triage, change nothing in the repo, on the PR or in the state file]"
allowed-tools: Bash(gh *), Bash(git *), Bash(jq *), Bash(bash *), Bash(npm *), Bash(npx *), Bash(aw-run *), Bash(SHARED_DIR=*), Agent, Read, Write, Edit, Skill, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Address PR Review

Fixes what reviewers flagged on a PR, then replies on GitHub and resolves each thread it closed. Run it as often as you like: each run starts from what is still open.

Two sources feed one work list:

1. **GitHub is the source of truth** for comments on the PR. That means every unresolved review thread, outdated ones too, and the top-level PR comments. Humans and review bots both count.
2. **The saved review file** `$AW_DIR/reviews/{number}.json` is optional. When it exists, its unaddressed `/review` findings join the list. Most of them were never posted, so they have no GitHub comment.

Each field of the review file and of `learnings.md`, with its writer and readers: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-file.md`.

The orchestrator keeps only state, routing and the report in its own context (`skills/_shared/thin-orchestrator.md`). Bodies, diffs and test logs go to files under `$AW_DIR/reviews/` and to subagents by path.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Under Sindri (`AW_RESULT_SKILL=addressReview` or `AW_SANDBOX=1`)

When running in a Sindri sandbox (`AW_SINDRI_WORKTREE` or `AW_SANDBOX=1`, whether as a standalone `address-review` Step or a subagent of `prChampion`):

- **Stay in `$AW_SINDRI_WORKTREE`.** Never run `gh pr checkout {N}` and never `cd` into another worktree from `git worktree list` (sibling worktrees are outside the sandbox and fail with `Operation not permitted`). Sindri starts `$AW_SINDRI_WORKTREE` at the PR's head commit on its own local branch (`$AW_SINDRI_BRANCH`). If the remote PR branch moved, sync in place with `git fetch --no-tags --refmap="" origin "<headRefName>" && git merge --ff-only FETCH_HEAD` (never plain `git fetch origin <branch>`, which writes to read-only `refs/remotes`).
- **Push to the PR's head branch explicitly.** In Step 8: `git push origin "HEAD:refs/heads/${AW_SINDRI_PR_BRANCH:-<headRefName>}"` (or `HEAD:refs/heads/$AW_SINDRI_BRANCH` if neither is known).
- **Questions become `waiting`** when `AW_RESULT_SKILL=addressReview` (for example, a finding that needs a product decision), never AskUserQuestion.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment, thread reply or review, and change no remote ref. Run no `resolveReviewThread` mutation. Do the file edits, the local checks and the state file update. Print each git or gh write you would have run under a `Would run:` heading: every reply and every `resolveReviewThread` gets its own line.

Reads stay on in `readonly`: `gh pr view`, `gh pr diff`, the REST comment list and the GraphQL thread query.

`readonly` still edits local files. The mode that changes nothing is [`--plan`](#plan-mode---plan), and it works under both git modes.

## Plan mode (`--plan`)

With `--plan` the run stops after triage. It shows what a full run would do and changes nothing in the repo, on the PR or in the state file.

1. Run Steps 1 to 5 as written. `--all` still widens the list.
2. Write the work list `$AW_DIR/reviews/{N}-worklist.json` as Step 4 says.
3. Write the triage to `$AW_DIR/reviews/{N}-triage.json`, also when you triaged inline.
4. Print the plan below.
5. End with the [Result block](#result-block): `fixed` is 0, `remaining` is the number of items on the list that aren't `resolve_only`.

A `--plan` run never does any of these:

- Check out a branch or commit, or edit, stage, commit or push a file of the repo.
- Reply to a comment, post a PR comment or run `resolveReviewThread`.
- Dispatch an implementer or run the tests.
- Create or edit the state file `$AW_DIR/reviews/{N}.json`. No item gets `addressed`, and `human_comments_fetched_at` stays as it was.
- Write `$AW_DIR/reviews/learnings.md`.
- Print a `Would run:` list. The plan replaces it.

The plan, one block per triage group and one line per item:

```
Plan for PR #{N}: "{title}" (--plan: nothing changed)

src/export (2 items)
  fix       blocking  review           corr-0          src/export.js:3  CSV cells are not escaped
  fix       issue     rounds-bot[bot]  gh-thread-5001  src/export.js:3  Quote every cell -> resolves PRRT_kwRounds1
src/parse (1 item)
  question  issue     mira-dev         gh-thread-5002  src/parse.js:3   Why parseInt here? -> resolves PRRT_kwHuman2

Threads a full run would reply to and resolve: PRRT_kwRounds1, PRRT_kwHuman2
Local only (no GitHub call): corr-0
Left out: 1 suggestion/nit (pass --all to include)
Files: <path of the work list>, <path of the triage file>
Run /addressReview {N} without --plan to do the work.
```

The columns are action, severity, source, item id, place and the triage summary. The source is `review` for a saved finding and the author's login for a GitHub item. A `resolve_only` item shows the action `resolve`. Name a thread by its `thread_id`; an item without one goes on the `Local only` line.

## Step 1: Resolve the PR

An argument that starts with `--` (`--all`, `--plan`) is a flag, never the PR. The PR argument is the one that is left, a number or a URL. `/addressReview --plan` has no PR argument.

**If a PR argument was provided**, use it directly:
```bash
gh pr view <argument> --json number,title,headRefName,baseRefName,url,headRepository
```

**If no PR argument**, find the PR for the current branch:
```bash
gh pr list --head "$(git branch --show-current)" --json number,title,url
```

If several PRs match, **Ask the user** to pick one. If none match, stop: "No open PR found for the current branch. Use `/addressReview <number>` to name one."

Take the owner, the repo name and the number from the URL. Each bash block runs in its own shell, so a block that uses `$O`, `$R` or `$N` sets them first. Source the slug helper in every bash block that uses `$AW_DIR`:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
mkdir -p "$AW_DIR/reviews"
```

## Step 2: Read the open comments from GitHub

Write both reads to files. Don't print the bodies into your context.

**Unresolved review threads** (GraphQL). Read every page: a PR can have more than 100 threads, and an open one past the 100th still counts. A failed read stops the run; it never counts as zero threads. Keep `isOutdated` threads: a moved line doesn't mean the concern is gone. GraphQL drops the `[bot]` suffix from a bot's login, so add it back when `__typename` is `Bot`:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
O="{owner}"; R="{repo}"; N="{N}"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/scripts/review-threads.sh" "$O/$R" "$N" > "$AW_DIR/reviews/$N.threads-all.json" \
  || { echo "addressReview: the review threads read failed; stop and report it" >&2; exit 1; }
jq '[.[] | select(.isResolved | not) | .comments.nodes[0] as $c
     | {id: "gh-thread-\($c.databaseId)", source: "github", type: "inline",
        author: (if $c.author.__typename == "Bot" then "\($c.author.login)[bot]" else $c.author.login end),
        path, line: (.line // .originalLine), outdated: .isOutdated, body: $c.body, created_at: $c.createdAt,
        posted_comment_id: $c.databaseId, thread_id: .id,
        replied_by: [.comments.nodes[1:][].author | if .__typename == "Bot" then "\(.login)[bot]" else .login end]}]' \
  "$AW_DIR/reviews/$N.threads-all.json" > "$AW_DIR/reviews/$N.address-threads.json"
```

Each thread carries both ids. Step 9 replies with `posted_comment_id` and resolves with `thread_id`. `replied_by` lists the logins of the later comments in the thread, with `[bot]` added back like `author`. Step 4.3 reads it.

**Top-level PR comments** (REST), newer than the `human_comments_fetched_at` cursor in the state file (none on the first run):

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
O="{owner}"; R="{repo}"; N="{N}"
CURSOR="$(jq -r '.human_comments_fetched_at // empty' "$AW_DIR/reviews/$N.json" 2>/dev/null)"
gh api "repos/$O/$R/issues/$N/comments" --paginate \
  --jq '.[] | {id: "gh-comment-\(.id)", source: "github", type: "general", author: .user.login, path: null, line: null,
               body, created_at, posted_comment_id: .id, thread_id: null}' \
  | jq -s --arg since "${CURSOR:-1970-01-01T00:00:00Z}" '[.[] | select(.created_at > $since)]' \
  > "$AW_DIR/reviews/$N.address-comments.json"
```

If a read fails (no network, no token, a refused call), say so in the report and go on with what you have. Never stop the run on it when the state file has work.

## Step 3: Keep the reviewers, drop the noise

Never drop every `[bot]` author. Review bots post real findings.

1. **Configured list.** Read `reviewBots` (a JSON list of logins) from the repo config:
   ```bash
   RC="$SHARED_DIR/repo-config.sh"
   if [ -x "$RC" ]; then BOTS="$("$RC" get repo reviewBots)" || BOTS=""
   elif [ -f .agentic-workflow/repo.json ]; then BOTS="$(jq -c '.reviewBots // empty' .agentic-workflow/repo.json)"
   fi
   ```
   With a list, a `[bot]` author stays only when the list names it. Humans always stay.
2. **No list.** Keep every bot that opened an inline review thread on this PR. On top-level comments, keep `rounds-bot[bot]`, `cursor[bot]`, `coderabbitai[bot]`, `copilot-pull-request-reviewer[bot]` and any bot that also opened a thread here. Drop every other bot comment: CI status, deploys, preview links, coverage summaries.
3. **Own replies.** Drop top-level comments by the login that runs this skill. They are this skill's replies from an earlier run. Step 4.3 reads the same login:
   ```bash
   ME="$(gh api user --jq .login 2>/dev/null)" \
     || ME="$(gh api graphql -f query='{viewer{login}}' --jq '.data.viewer.login | sub("\\[bot\\]$"; "") + "[bot]"')"
   ```
   A GitHub App installation token gets a 403 from `gh api user`. GraphQL's `viewer` is then the App's bot. Some hosts return its login with the `[bot]` suffix and some without it, so the second line strips a trailing `[bot]` and adds it once: never `name[bot][bot]`.

## Step 4: Build the work list

1. **Local findings.** If `$AW_DIR/reviews/{N}.json` exists, take every `reviewers[].issues[]` entry with `addressed: false`. Default: severity `blocking` and `issue` only. `--all` adds `suggestion` and `nit`. An entry without `source` is `source: review`. An entry with `source: github` skips the severity filter and keeps `source: github`. An old file with `diff_position` and no `line` still works: keep the path and treat the line as unknown. An entry with `addressed: false` can carry a saved `fix_commit`: an earlier run committed the fix and didn't push it. That entry is ordinary work, not a Step 4.3 put-back item, and Step 7 takes its commit. So is a gate finding that `/review` reopened: it keeps the `fix_commit` of its last close. If the file doesn't exist, go on with GitHub alone.
2. **Merge by id.** Match each GitHub thread against every entry of the file, also the ones Step 4.1 left out for severity. A GitHub thread whose `thread_id` or `posted_comment_id` matches a local entry is one item. It keeps the local `id`, severity, `source` (Step 10's learnings read it), `fix_commit` and `body`. For a `source: review` entry that body is the full finding that /postReview posted. It gains the GitHub `thread_id` and `posted_comment_id`.
3. **Addressed, still open.** A GitHub thread whose matching entry has `addressed: true` is one of five cases. First list the gate items that closed as `fixed` on evidence alone. They have no `fix_commit`, like a fix that a `readonly` run left uncommitted, and the script tells the two apart:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   A="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/addressReview"
   [ ! -f "$AW_DIR/reviews/{N}.json" ] || bash "$A/scripts/gate-items.sh" --evidence-only "$AW_DIR/reviews/{N}.json"   # one id per line
   ```
   Then take the first case that fits:
   - The script listed the entry's id. With `replied_at`, mark the item `resolve_only: true`. Without it, the reply call failed: mark the item `reply_pending: true`, with the text from `reply_body`. Never put it back on the list as work, and don't read `replied_by` here: that can be the reply of an earlier close.
   - The entry's `outcome` is `answered`, `rejected` or `n/a`, and the reply is on GitHub. The reply is on GitHub when the entry has `replied_at`. For an entry with no `replied_at`, the reply is on GitHub when the thread's `replied_by` holds `$ME`, the login from Step 3.3. Mark the item `resolve_only: true`. Step 9 resolves the thread and posts no new reply.
   - The entry's `outcome` is `answered`, `rejected` or `n/a`, and the reply is not on GitHub: a `readonly` run only printed it, or a full run's reply call failed. The item is not `resolve_only`. Mark it `reply_pending: true`. Step 9 posts the reply, then resolves the thread. Take the reply text from the entry's `reply_body`; a `rejected` entry with no `reply_body` uses ``Not changed: <rejected_reason>``, and an `n/a` entry uses ``n/a: <rejected_reason>``. An `answered` entry with no `reply_body` has no text to post: put it on the list as work, so this run answers it again.
   - The entry has a non-null `fix_commit`. Mark the item `resolve_only: true` and carry that `fix_commit`. Step 9 replies with that sha and resolves the thread.
   - The entry has `fix_commit: null` and the script did not list it: a `readonly` run edited the files and committed nothing, so no fix is on the remote. The item is not `resolve_only`. Put it on the list as work, like an entry with `addressed: false`. This run fixes, commits and pushes it, and Step 10 writes the real `fix_commit`. The `readonly` edit can still be in the checkout, uncommitted. Step 6 finds it and Step 7 commits it.
4. **GitHub items skip the severity filter.** An open thread is open until it gets a fix or a written answer, so even a nit thread stays on the list.
5. **Write the list** with each item's full `body` to `$AW_DIR/reviews/{N}-worklist.json`. Implementers read bodies from this file, never through `gh api`.

Report the counts, then go on:
```
PR #{N}: "{title}"
Open: X GitHub threads (Y from review bots), Z top-level comments, W local findings
  (V suggestions/nits left out, pass --all to include)
Already addressed: M
```

A merged item whose local entry has `addressed: false` counts once. With a `source: review` entry it counts as a local finding, in W. It counts in W also when its severity is below the default filter and the run has no `--all`. It never counts in V. With a `source: github` entry it counts in X when it has a `thread_id`, else in Z. X also counts the GitHub threads with no local match.

M is every entry of the file with `addressed: true`, minus the ones Step 4.3 put back on the list as work. Those count like an entry with `addressed: false`. A `resolve_only` item counts in M only, never in X or W.

A `resolve_only` item is still on the list: the list is empty only when it holds no item.

If the list is empty, stop: "Nothing open on PR #{N}. Run /postReview if the saved review isn't published yet."

## Step 5: Triage by module

Group the items so one implementer owns each module: a package, a folder or a single file. Two groups never touch the same file. Each group gets the house rules its files live under.

- **5 items or fewer:** triage inline. Read [address-triage-prompt.md](address-triage-prompt.md) and apply its rules yourself.
- **More than 5:** **Spawn a subagent** (tier: fast) with the triage prompt. Write the diff first with `gh pr diff "$N" > "$AW_DIR/reviews/$N.address.patch"`. Never write to `{N}.patch`: that file is the filtered diff of `review`. Pass the paths of the work list and the patch, the changed files (`gh pr diff "$N" --name-only`) and the output path `$AW_DIR/reviews/{N}-triage.json`. Read only its 5-line answer.

The triage output is a JSON array of groups: `module`, `files`, `focus`, `rules`, `exemplars` and `items`. `rules` lists the nearest `AGENTS.md` and each rule file that governs the files. `exemplars` lists files that show the house pattern. Each item carries its id, severity and `action: fix | question`.

## Proof gate items

A gate item is a finding with a `gate` field: `proof`, `regression`, `sprawl` or `performance` (`$SHARED_DIR/review-proof-gates.md`). `/review` writes the field. List the gate items of the review file with the script, and take the ones on the work list:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
A="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/addressReview"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "$A" scripts/gate-items.sh scripts/gate-close.sh || exit 3
[ ! -f "$AW_DIR/reviews/{N}.json" ] || bash "$A/scripts/gate-items.sh" "$AW_DIR/reviews/{N}.json"   # <id><TAB><gate> per gate item
```

With no review file (a run on GitHub threads alone) there is no gate item, and the block prints nothing. Exit 3 means the toolkit checkout is older than this skill: stop and quote the lines it printed. Exit 2 means the script can't read the file or an entry's `gate`: stop and quote the line it printed, which names the entry. Write the gate the script printed into the item's work list entry as `gate`, so the implementer and Step 7 read it from there.

Never pick a gate item by a word in its id, summary or body. A finding titled "Regression: parse() drops the 30s default" with no `gate` field is an ordinary finding and needs no evidence file. An older review file has no `gate` field: there the script lists the findings of the `proof-and-performance` lens, the code-index duplicates, and a carried finding whose text says "performance gate", "regression gate" or "proof gate". A GitHub comment is never a gate item.

A gate item is closed by evidence or by a reason a reader can check, never by a reply alone. Step 7 decides each one with `scripts/gate-close.sh`.

Under `--plan`, skip this whole section: a plan-only run reads no observability, writes no baseline and asks nothing. Otherwise run it before Step 6 dispatch:

0. **Clear the old decisions.** Once per run, before you write any `n/a` of your own, delete the file an earlier run left. Its `n/a` would close an item this run dispatched:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   rm -f -- "$AW_DIR/reviews/{N}-result-orchestrator.json"
   ```
1. **Performance.** Write the baseline to `$AW_DIR/reviews/{N}-evidence/<id>-baseline.md`. Never write it to `<id>.md`: that file is the implementer's output. Line 1 is `source: production` or `source: local`. Then come the numbers, the query, panel or command used, and the expected delta. Take the first case that fits:
   - **The repo has production metrics you can read.** Read the baseline from the repo's observability, read-only: metrics, traces, query plans (`EXPLAIN`, never `ANALYZE` on a write), production latency and transaction duration. Use the observability tools the repo and host name. Read a production database only through a read-only role or a replica. With only write credentials (the app's own `DATABASE_URL`, an admin login), run nothing on it: stop and **Ask the user** for read-only access (under Sindri, `waiting`). Write `source: production`.
   - **No production, or no access to its metrics.** Measure on this machine, read-only, and write `source: local`: `EXPLAIN QUERY PLAN` (SQLite) or `EXPLAIN` on a local DB for a query, or a timed run of the old and the new path on the same input. "No access" is a reason to measure locally, never a reason to close the item.
   - **Nothing to measure, or the gate does not apply.** The path the finding names is no query, no loop over IO, no cron and no hot path (`$SHARED_DIR/review-proof-gates.md`, "Hot path"). Write no baseline and don't dispatch the item. Give it the result `n/a` with a reason that names the `file:line` showing it. Step 9 replies `n/a: <reason>`. This item has no group and no implementer. Write its result yourself to `$AW_DIR/reviews/{N}-result-orchestrator.json`, in the shape of an implementer's result file. Step 7.3 reads it there. Steps 9 and 10 then take the item without a commit and without a verify verdict.
   - **Something to measure and no way to measure it here.** Say what is missing and **Ask the user** (under Sindri, `waiting`).

   Never write a baseline from memory.
2. **Proof and regression.** The implementer runs the rule, detector or changed path over the real artifact the finding names, plus negative controls, and old vs new for a regression. Output goes to the same evidence folder. A miss is a bug in the change: fix the change, then rerun.
3. **Sprawl.** The implementer replaces the copy with the existing helper (the finding names its `file:line`), or extends that helper when it falls short. It never keeps a second version.
4. **No deferral.** A blocking performance or duplication finding is never `answered` with "will monitor", "follow-up" or "same as before". It is `fixed` with an evidence path, or `unresolved` with the reason evidence could not be gathered, and the run reports it under WARNING. A finding that is wrong is still `rejected`, with a reason a reader can check: a `file:line`, or the search that was run and what it found. That closes the item with no evidence file.
5. **Record.** Put the evidence path in the reply ("Fixed in `<sha>`. Evidence: `<path>`") and in the state-file entry's `evidence` field.
6. **Old evidence.** A file an earlier run left at `<id>.md` would close this run's item with nothing run. Right before Step 6 dispatch, move it aside for every gate item you dispatch:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   A="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/addressReview"
   bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "$A" scripts/gate-evidence-aside.sh || exit 3
   bash "$A/scripts/gate-evidence-aside.sh" "$AW_DIR/reviews/{N}-evidence" <id> <id> ...
   ```
   The script renames `<id>.md` to `<id>.prev-<n>.md` and deletes nothing. It leaves `<id>-baseline.md` alone. Never pass a `resolve_only` item: its saved file is the evidence its reply names.

## Step 6: Check out and dispatch implementers

**Under `--plan`, stop here.** Print the plan from [Plan mode](#plan-mode---plan) and go to the [Result block](#result-block). Run nothing from Steps 6 to 11.

Check out the PR branch:
```bash
gh pr checkout {N}
```

Before dispatch, list each group's files that already have an uncommitted edit:
```bash
git status --porcelain -- <group files> | cut -c4-
```
These are the group's dirty files. Take them only for a group that holds a put-back item: a Step 4.3 entry with `addressed: true` and `fix_commit: null`. A `readonly` run can leave that item's fix there with no commit, so they count as this run's change.

In any other group, a dirty file is the person's own work. Outside `readonly`, stop before dispatch and **Ask the user** to commit or move the edit first, naming each file (under Sindri, `waiting`). Never commit it. In `readonly`, go on: the run commits nothing, and its `Would run:` list leaves these files out of `git add`.

Then **Dispatch in parallel** one implementer per group (per `_shared/parallel-dispatch.md`). Each is a **Spawn a subagent** of type `lean-coder` (tier: default). A host without `lean-coder` uses a general-purpose subagent that can edit files. Each brief is [implementer-prompt.md](implementer-prompt.md) with:

- `{module}`, `{focus}`, `{files}`, `{rules}`, `{exemplars}` and `{item_ids}` from the group.
- `{worklist}`: the absolute path of `$AW_DIR/reviews/{N}-worklist.json`.
- `{result_file}`: `$AW_DIR/reviews/{N}-result-<module-slug>.json`.
- `{evidence_dir}`: `$AW_DIR/reviews/{N}-evidence`.
- `{number}` and `{branch}`.
- `{dirty_files}`: the dirty files of a put-back group, or `none`.
- The reuse check: before an implementer creates a new file, helper, hook, query, schema or shared constant, it follows part 1 of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/reuse-gate.md` (Sindri `context_query` and `context_neighbors`, then `rg` in `packages/` and the sibling folders), and calls what the repo already has. It adds a `reuse` list to its result file, one line per new thing: `reused <symbol> at <path:line>` or `new <symbol>: <why distinct>`. A fix that edits existing lines needs no lookup.

Implementers edit files only. They don't commit, push or call `gh`. With no subagent capability, do each group's work yourself in order, following the implementer prompt.

When every implementer returns, check that every result file exists and isn't empty (`parallel-dispatch.md` rule 3). A missing result file means that group's items stay open.

## Step 7: Commit and verify

1. **Commit per group**, in order, from the orchestrator (one index, no race):
   ```bash
   git add -- <the group's changed_files and dirty files>
   git commit -m "fix: <group focus>" -m "Addresses review on #<N>:
   - [<severity>] <summary> (<item id>)"
   ```
   Record each group's sha with `git rev-parse HEAD`. The file list is the result file's `changed_files`, plus the dirty files of a put-back group from Step 6. A group with no `fixed` item gets no commit: only `resolve_only` items, answers or rejections.

   Save the sha before Step 8 pushes, so a failed push can't lose it. Write it into the `fix_commit` of each of the group's `fixed` items in `$AW_DIR/reviews/{N}.json`, never into one with `evidence_only: true`, and keep `addressed: false`. An item with no entry gets one, as Step 10 adds it. In `readonly`, write no `fix_commit`.

   A group with a `fixed` item can have nothing to stage (`git diff --cached --quiet` exits 0). Then skip `git commit`. A gate item needs no search: its evidence can close it without a commit, and Step 7.3 decides that and names its commit, if it has one. Find the commit of each ordinary `fixed` item in this order:
   1. Its saved `fix_commit` from an earlier run, when that sha is on the branch:
      ```bash
      git merge-base --is-ancestor <fix_commit> HEAD
      ```
   2. Otherwise, for an item with a GitHub comment, the newest commit on the branch that touches the group's files and is newer than that comment. Take `created_at` from Step 2's read: the first comment of the thread, or the top-level comment.
      ```bash
      git log -1 --format=%H --since=<created_at> HEAD -- <the group's files>
      ```
      This finds a fix the person committed by hand (Step 11 tells them to), and a fix whose saved sha a rebase or squash replaced. Write the sha it prints into the item's `fix_commit`, except in `readonly`. An item with no GitHub comment has no second check.

   Step 8's push sends that commit when the remote lacks it. When both checks find nothing, an ordinary item has no commit and stays open. It gets no reply without a commit from these checks.
2. **Verify in a subagent.** **Spawn a subagent** (tier: default) to run the tests and, for user-facing fixes, the app check. Its brief:
   - Detect the runner per `$SHARED_DIR/test-runner-detection.md` and run `aw-run -- <TEST_CMD>` (`capabilities.md` "Run a command with long output"). It reads failing lines with `aw-run show <run folder> --grep RE`, never the whole log.
   - For fixes to routes, UI components or styles: **Invoke skill `verify-app`** with `--yes` and a journey over each changed flow. A desktop UI fix goes the same way (it dispatches to `verify-desktop`).
   - Write the full output to `$AW_DIR/reviews/{N}-verify.md` and answer in the `thin-orchestrator.md` shape: `verdict: pass | fail`, the artifact path, up to 5 lines naming the failing tests or flows.

3. **Decide each gate item.** For each item of Proof gate items that has an entry in a result file's `results[]`, run the close rule. An item in `unresolved[]` has no status to pass: it stays open, and the script is not run for it. It is a script, so the same result gets the same answer on every run:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   A="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/addressReview"
   bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "$A" scripts/gate-close.sh || exit 3
   F="$AW_DIR/reviews/{N}-result-<module-slug>.json"   # never type a reason or a path into the call: bash runs what is in backticks
   R="$(jq -r --arg id "<id>" '.results | map(select(.id == $id)) | last | .reason // empty' "$F")"   # two entries with one id: the last one counts, its status too
   E="$(jq -r --arg id "<id>" '.results | map(select(.id == $id)) | last | .evidence // empty' "$F")"; case "$E" in /*) ;; ?*) E="$AW_DIR/$E" ;; esac   # absolute, or relative to $AW_DIR
   C="$(jq -r --arg id "<id>" 'first(.reviewers[].issues[] | select(.id == $id)) | .fix_commit // empty' "$AW_DIR/reviews/{N}.json")"   # Step 7.1 saved it, on this run or an earlier one
   bash "$A/scripts/gate-close.sh" --gate <proof|regression|sprawl|performance> --status <fixed|answered|rejected|n/a> \
     --reason "$R" --evidence "$E" --fix-commit "$C" \
     --baseline "$AW_DIR/reviews/{N}-evidence/<id>-baseline.md"
   ```
   `--gate` is the item's gate from `gate-items.sh`. A result with no reason or no evidence passes an empty value, and the script reads it as none. For an item you gave `n/a` yourself under Proof gate items, first write its result in the same shape to `$AW_DIR/reviews/{N}-result-orchestrator.json` with the Write tool, and read that file. Exit 3 means the toolkit checkout is older than this skill: stop and quote the lines it printed. Exit 2 from `gate-close.sh` is a usage error and no decision: the gate or the status is not on its list. Correct the call and run it again; never read exit 2 as open or as closed. The script prints `decision=close` or `decision=open`, then `reason=`.
   - `decision=close`: the item goes on to Steps 9 and 10 with the `outcome=` it printed. A `rejected` or `n/a` item closes on its reason, with no evidence file. A `fixed` item also gets `fix_commit=`: a sha that is on the branch, or `none`. With `none`, outside `readonly`, it is an evidence-only fix: no commit is its fix, and the evidence closes it. In `readonly`, `none` says only that nothing was committed, so the item is a `fixed` item like any other.
   - `decision=open`: the item stays open, also when the implementer reported `fixed`. The printed reason is its `unresolved_reason`. A `fixed` item stays open when its evidence file is missing or empty, or when its evidence path is the baseline file.

A `fail` verdict keeps the items of the groups it names open. When you can't tie the failure to a group, every item stays open. Never mark an item of a group addressed without a passing verdict. An `n/a` you set yourself has no group, so it needs none.

## Step 8: Push once

Only after a `pass`, and before the push, run the duplicate gate: part 2 of `$SHARED_DIR/reuse-gate.md` (`sindri index duplicates --repo . --base <PR base ref> --head HEAD --json`, through `/review`'s `dup-index.sh`). Skip it in `readonly` (print it under `Would run:`) and for a run whose fixes only edited existing lines and added no new symbol. Use the PR's base ref as `BASE`, not a fixed `origin/main`. Collapse each blocking or issue logic duplicate your fixes added into the existing helper, commit that, and run the Step 7 verify again on it before the push; or record an `intentional` disposition with its reason in the report. An `unavailable` answer is written down, never a pass. Then `git push origin {branch}`. Implementers never push, so there is one push and no race.

Then read the head to save. Step 10 writes it on each gate item it closes, and `/review` compares with it to see if the code changed after the close. Run this after the push, whether it landed, was rejected or did not run:
```bash
A="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/addressReview"
bash "$A/scripts/gate-close.sh" head {branch}   # closed_head_sha=<sha>, on_pr=yes|no
```
The script prints the newest commit that our `HEAD` and the PR share. After a push that landed, that is our `HEAD`. After a rejected push it is a commit from before the other person's work, so the next review sees that work as a change. Never save the PR's head yourself: it can be a commit no gate has seen. On exit 1, save no `closed_head_sha`. In `readonly`, don't run it and save none.

## Step 9: Reply and resolve on GitHub

Only for GitHub-backed items, after the push, so the sha in the reply exists on the remote. An item with `posted_comment_id: null` gets no GitHub call of any kind: it only changes in the state file.

For each item, by its result:

| Result | Reply | Resolve the thread |
|--------|-------|--------------------|
| `fixed` | ``Fixed in `<sha>`: <what changed>`` (a gate item adds ``Evidence: `<path>` ``) | yes, after the reply |
| `fixed`, evidence only (a gate item with `fix_commit=none`) | ``No code change in this run: <what the evidence shows>. Evidence: `<path>` `` | yes, after the reply |
| `answered` (a question) | the answer | yes, after the reply |
| `rejected` | `Not changed: <the technical reason a reader can check>` | yes, after the reply |
| `n/a` (a proof gate item only) | `n/a: <reason>` | yes, after the reply |
| `unresolved` | none | no: it stays open for the next run |

Outside `readonly`, a `fixed` item gets the reply and the resolve only when it has a commit from Step 7 and the Step 8 push succeeded. That commit is the group's commit of this run, or the one Step 7 found for an item with nothing to stage. An evidence-only fix needs no commit. It needs `on_pr=yes` from Step 8: then the code its evidence ran on is on the PR. Its reply names no sha. Any other `fixed` item without both gets no reply and no resolve, and neither does an evidence-only fix without `on_pr=yes`. Step 10 keeps it `addressed: false`.

A `resolve_only` item has no result from this run. With a `fix_commit` it gets the reply ``Fixed in `<fix_commit>` `` and the resolve. A gate item whose entry has a saved `evidence` path adds ``Evidence: `<path>` `` to that reply, like a `fixed` item of this run. Without a `fix_commit` (its `outcome` is `answered`, `rejected` or `n/a`, or it is an evidence-only fix) it gets the resolve alone: its `replied_at` or the thread's `replied_by` shows the reply is already on GitHub. A `reply_pending` item gets its reply, then the resolve.

Never resolve a thread whose reply call failed. This holds for every item with a reply: `fixed`, `answered`, `rejected`, `n/a`, `reply_pending` and a `resolve_only` item with a `fix_commit`. Skip the resolve and go on to the next item. Step 2 reads only open threads, so a thread resolved without its reply never comes back. Commands:

```bash
O="{owner}"; R="{repo}"; N="{N}"
# Reply in an inline thread (needs posted_comment_id)
gh api "repos/$O/$R/pulls/$N/comments/$CID/replies" -f body="$BODY"
# Reply to a top-level comment (no thread to reply in)
gh pr comment "$N" --body "> $FIRST_LINE_OF_COMMENT

$BODY"
# Resolve (needs thread_id)
gh api graphql -f query='mutation($t:ID!){resolveReviewThread(input:{threadId:$t}){thread{isResolved}}}' -f t="$THREAD_ID"
```

Run the reply only when `posted_comment_id` is non-null, and the resolve only when `thread_id` is non-null. In `readonly`, print each one under `Would run:` with the real ids.

## Step 10: Update the state file and the learnings

Edit `$AW_DIR/reviews/{N}.json` in place. If it didn't exist, create it with `pr`, `reviewed_at: null`, `posted: false` and `reviewers: []`.

1. **Each item with a result.** Set `addressed: true` for `fixed`, `answered`, `rejected` and `n/a` (when its group passed verification, and for a gate item only when Step 7.3 printed `decision=close`; an `n/a` you set yourself under Proof gate items has no group and needs only that `decision=close`), plus `addressed_at`, `addressed_by` (the module), `fix_commit` (null in `readonly`, for an answer, for `n/a` and for an evidence-only fix; for any other gate item the sha Step 7.3 printed), `evidence` (a proof gate item's evidence path, absolute, from the result file; never the `-baseline.md` file), `closed_head_sha` (a proof gate item only, for every outcome: the `closed_head_sha` Step 8 printed; left out in `readonly`) and `outcome`. For `answered`, `rejected`, `n/a` and an evidence-only fix, also set `reply_body` to the reply text. Set `replied_at` to now only when the reply call ran and succeeded on GitHub: never in `readonly`, never for an item with `posted_comment_id: null`. A `reply_pending` item whose reply went out gets `replied_at` too. A `rejected` item also gets `rejected_reason`, and so does an `n/a` item: its reason. An `unresolved` item keeps `addressed: false`, gets `unresolved_reason` and gets `fix_commit: null`, so a later run never cites an old sha for it. Outside `readonly`, a `fixed` item that Step 9 left open also keeps `addressed: false`. Its `unresolved_reason` names what happened on this run. It is `"verify failed: <the failing tests>"` when Step 7.2 failed for its group. It is `"the push failed: <git's error line>"` when it has a commit and the push failed, and `"no fix was committed for this item"` when an ordinary item has no commit. An evidence-only fix without `on_pr=yes` gets `"the code the evidence ran on is not on the PR"`. A failed verify or push keeps the `fix_commit` that Step 7 saved, so the next run pushes it. A `resolve_only` item has no result: it keeps its `fix_commit`, `closed_head_sha`, `evidence`, `addressed_at`, `addressed_by`, `outcome`, `reply_body` and `replied_at`.
   An item whose reply call failed in Step 9 gets no `replied_at`, and its thread stays open. Set its `unresolved_reason` to `"the reply failed: <gh's error line>"`. The next run sees the open thread: Step 4.3 posts the stored reply then, and resolves the thread after it.
2. **GitHub items.** Store them under a reviewer entry `{"agent": "github", "focus": "PR threads and comments", "issues": [...]}` with `source: github`, `author`, `posted_comment_id` and `thread_id`. A local finding that matched a thread keeps its place and gains `thread_id` and `posted_comment_id`.
3. **Top level.** Set `human_comments_fetched_at` to the time of the Step 2 read, and `last_addressed_at` to now.

Then append one line per outcome to `$AW_DIR/reviews/learnings.md`, only for `source: review` items. The line formats are part of the shared contract (`review-file.md`):

```
- 2026-12-15 CAUGHT <finding-id> <path> — <one line: what the bug was>
- 2026-12-15 FALSE_POSITIVE <finding-id> <path> — <one line: the technical reason it was wrong>
```

`fixed` writes `CAUGHT`. `rejected` and `n/a` write `FALSE_POSITIVE`. Skipped, `unresolved` and `answered` items write nothing. An item whose entry had `addressed: true` when the run began writes nothing: an earlier run wrote its line. That covers every `resolve_only` item and every item Step 4.3 put back on the list.

## Step 11: Report

```
Address complete for PR #{N}: "{title}"

Fixed:
  • src/export — 2 items (commit abc1234), 2 threads resolved
  • src/parse — 1 item (commit def5678), local only
Rejected with a reply: 1 (cursor[bot] on src/auth.ts: the token is checked in middleware.ts:41)

WARNING: still open (addressed: false):
  [blocking] src/auth.ts — JWT not verified (reason: needs a refactor beyond the flagged code)
These are not deferred to a follow-up. Run /addressReview again or fix them by hand before shipping.
```

A finding that needs a product decision: **Ask the user** (under Sindri, `waiting`).

## Next steps

- `/review` — check that the fixes didn't add new problems
- `/shipRelease` — ship once no blocker is open

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/addressReview-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=addressReview`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`addressReview`), `artifacts` (absolute paths: the review state file `$AW_DIR/reviews/<pr>.json` and any files the fixes changed; under `--plan` the work list and the triage file), `summary` (one line),
plus `pr` (PR number); `fixed` (count of items this run fixed; a `resolve_only` item never counts); `remaining` (count of items still open, with `addressed: false`; a `resolve_only` item never counts).

```aw-result
{
  "skill": "addressReview",
  "pr": 412,
  "fixed": 4,
  "remaining": 1,
  "artifacts": ["/home/u/.agentic-workflow/acme-api/reviews/412.json", "/work/src/auth.ts"],
  "summary": "Fixed 4 of 5 items, pushed to the PR branch and resolved 3 threads; 1 open."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
