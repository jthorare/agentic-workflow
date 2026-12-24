---
name: postReview
description: "Use when you have a finished review saved locally and want its findings on the pull request: put the reviewers' comments on GitHub, publish the review, push the comments up. Posts one GitHub review with every new finding on its changed line. Not for running a review (use review) or fixing its findings (use addressReview)."
argument-hint: "[pr-number] [--request-changes]"
allowed-tools: Bash(gh *), Bash(git *), Bash(jq *), Bash(ls *), Bash(SHARED_DIR=*), Bash(S=*), Bash(bash *), Read, Write, AskUserQuestion
---
<!-- MEMORY: SKIP -->

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Post Review to GitHub

Reads the saved review and publishes it as **one** GitHub review: one API call, whatever the number of lenses. Each finding sits on its new-file line (`line` + `side: "RIGHT"`). A finding with no changed line goes in the review body. The skill never sends `APPROVE`.

The saved review is `$AW_DIR/reviews/{number}.json`. Each field's meaning, writer and readers: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-file.md`.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

The script `scripts/post-review.sh` does the parsing, the placement and the state file update. It reads and writes local files only. You run every `gh` call yourself, so the Git mode rules below decide what posts. Every bash block starts with:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"; source "$SHARED_DIR/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/postReview"; R="$AW_DIR/reviews"
bash "$SHARED_DIR/require-scripts.sh" "$S" scripts/post-review.sh || exit 3
bash "$SHARED_DIR/require-scripts.sh" "$SHARED_DIR" scripts/evidence-select.sh || exit 3
```

If a block ends at the `require-scripts.sh` line (exit 3), the toolkit checkout is older than this skill. A `No such file or directory` line for `require-scripts.sh` itself means the same thing: the toolkit is older. Stop: post nothing, quote the lines it printed and go to the [Result block](#result-block) with them as the `summary`.

## Step 1: Resolve the PR

Use the number from the argument. With no number, look it up from the current branch:

```bash
gh pr list --head "$(git branch --show-current)" --json number,title,url
```

If several PRs come back, **Ask the user** to pick one. `--request-changes` in the arguments sets `RC=--request-changes` for Step 3; otherwise `RC` is empty.

## Step 2: Load the saved review and the PR

Read `$R/{number}.json`. If it does not exist, stop: "No saved review for PR #{number}. Run `/review` first."

`posted: true` is no reason to stop. Step 3 skips every finding that GitHub already has, so a second run posts only the new ones.

Take `{owner}` and `{repo}` from the file's `pr.owner` and `pr.repo`. If they are missing, use `gh repo view --json owner,name`. Then write the PR facts and the diff to files. Never print the diff into your context:

```bash
gh pr view {number} --json number,title,url,headRefOid,headRefName,baseRefName,author,reviews > "$R/{number}.pr.json"
gh pr diff {number} > "$R/{number}.diff"
gh api user --jq .login        # the viewer: GitHub refuses REQUEST_CHANGES on your own PR
```

The reviewed head is `last_reviewed_sha` in the saved file, or `commit_sha` in an older file. If the PR's `headRefOid` is a different sha, the diff from `gh pr diff` does not match the reviewed lines. In that case, build the diff of the reviewed commit instead, when the commit is in the local clone:

```bash
git cat-file -e {sha} && git diff "$(git merge-base origin/{base} {sha})" {sha} > "$R/{number}.diff"
```

If the commit is not in the clone, pass `--hunks none` in Step 3. Every inline finding then goes up inline, and the HTTP 422 retry in Step 4 catches the lines GitHub refuses.

## Step 3: Build the one review

```bash
bash "$S/scripts/post-review.sh" hunks "$R/{number}.diff" > "$R/{number}.hunks.tsv"
EVIDENCE=$(bash "$SHARED_DIR/scripts/evidence-select.sh" pick --root "$AW_DIR/proof" --record evidence.md --pr {number} \
  --branch "$(jq -r '.headRefName // ""' "$R/{number}.pr.json")" --head "$(jq -r '.headRefOid // ""' "$R/{number}.pr.json")")
EVIDENCE=${EVIDENCE:+$EVIDENCE/evidence.md}
bash "$S/scripts/post-review.sh" build --state "$R/{number}.json" --pr "$R/{number}.pr.json" \
  --hunks "$R/{number}.hunks.tsv" --viewer {login} $RC \
  ${EVIDENCE:+--evidence "$EVIDENCE"} --out "$R/{number}.post.json" > "$R/{number}.plan.json"
```

`EVIDENCE` is the newest `proof/<stage-slug>/evidence.md` that belongs to this PR. The shared selector reads each file's front matter with the rule review uses for verification packs (`skills/_shared/evidence-pack.md`). A `pr:` field must name this PR. With no `pr:` field, `branch:` must equal the PR's head branch, or `head:` must start the PR's head sha. `/specToProvenPR` writes these fields.

When no file matches, `EVIDENCE` is empty and the body has no Evidence section. Never pick a file by hand: the newest file in `proof/` can be another PR's.

What the script does, in order:

1. Merges the issues of every lens into one list. Two issues with the same `id` are one finding, and the summary table names every lens that raised it. An issue with no `id` uses `path`, `line` and `summary` as its key.
2. Skips a finding that has `addressed: true` or a `posted_comment_id`. It also skips a finding whose `id` an earlier review body from this skill lists. That list is the `<!-- aw-review ... ids=... -->` marker in `.reviews` of the PR file. One kind goes up again: a gate finding that `/review` reopened (`reopened_at`) after the last review that lists its `id` and after the last post (`posted_at`). Its old comment sits in a resolved thread, where nobody sees that it is open again.
3. Places each finding:
   - `line` inside a diff hunk of its file: an inline comment `{path, line, side: "RIGHT", body}`.
   - `line` outside every hunk (an unchanged line): the review body, under "Findings not on a diff line".
   - Only `diff_position` (a file written before `/review` wrote `line`): an inline comment with GitHub's older `position` field.
   - `type: general` (or the old `top-level`), or no `path`: the review body.
4. Picks the event. The default is `COMMENT`. With `--request-changes` and at least one blocking finding in this review, it is `REQUEST_CHANGES`. On the viewer's own PR it stays `COMMENT`, because GitHub refuses the other value there.
5. Writes the POST body to `$R/{number}.post.json` and the plan to `$R/{number}.plan.json`. The body opens with a table of every finding (severity, id, lens, location) and ends with the `aw-review` marker. Each inline comment ends with `<!-- aw-finding: <id> -->`, which Step 5 uses to match it.

Read the plan, not the payload. If its `inline` and `body` lists are both empty, there is nothing new to post. Stop with "Nothing new to post on PR #{number}" and list the `skipped` findings with their reasons.

## Step 4: Post the review

One call:

```bash
gh api repos/{owner}/{repo}/pulls/{number}/reviews --method POST --input "$R/{number}.post.json" > "$R/{number}.response.json"
```

Send the body with `--input`. `gh api --field` cannot send an array of objects.

On HTTP 422 ("Pull request review thread line must be part of the diff" or a similar message), GitHub does not say which comment failed. Retry once with every finding in the body:

```bash
bash "$S/scripts/post-review.sh" build ... --body-only --out "$R/{number}.post.json" > "$R/{number}.plan.json"
```

Use the same arguments as in Step 3 and POST again. If the retry fails too, stop. Report GitHub's error, and leave the saved file as it was.

## Step 5: Save the comment and thread ids

The POST response holds the review `id`, not the comment ids. Fetch both kinds of id and write them back:

```bash
REVIEW_ID=$(jq .id "$R/{number}.response.json")
gh api "repos/{owner}/{repo}/pulls/{number}/reviews/$REVIEW_ID/comments" --paginate > "$R/{number}.post-comments.json"
gh api graphql --paginate -F owner={owner} -F name={repo} -F number={number} -f query='
  query($owner: String!, $name: String!, $number: Int!, $endCursor: String) {
    repository(owner: $owner, name: $name) { pullRequest(number: $number) {
      reviewThreads(first: 100, after: $endCursor) {
        pageInfo { hasNextPage endCursor }
        nodes { id path line comments(first: 1) { nodes { databaseId } } } } } } }' > "$R/{number}.post-threads.json"
bash "$S/scripts/post-review.sh" backfill --state "$R/{number}.json" --plan "$R/{number}.plan.json" \
  --comments "$R/{number}.post-comments.json" --threads "$R/{number}.post-threads.json"
```

The backfill matches each posted comment to its finding by the `aw-finding` marker, then by `path` + `line` (or `position`). It sets the comment's REST `id` as `posted_comment_id`. It sets the node `id` of the thread whose first comment is that comment as `thread_id`. Every lens's copy of a merged finding gets both ids. It also sets `posted: true` and `posted_at`, and writes the whole file in one move.

It prints `matched`, `unmatched` (no comment found) and `no_thread` (a comment but no thread). List both kinds in the report. Findings in the review body keep both ids null; the `aw-review` marker stops a second run from posting them again.

## Step 6: Report

```
Posted to PR #{number}: "{title}" as one review ({event})

  Inline (2):  src/auth.ts:42  auth-jwt-not-verified (security-sentinel, correctness)
               src/api.ts:17   api-order-query-injection (security-sentinel)
  In the body (2): src/cache.ts:8 cache-no-ttl (not on a changed line)
                   orders-no-index (general)
  Skipped (0)

1 API call to post. Ids saved: 2 comments, 2 threads. Unmatched: none.
View: {pr_url}
```

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

Under `readonly`, run Steps 1 to 3 in full: they only read GitHub and write files under `$R/`. Do not run Step 4 or Step 5. Under `Would run:`, print the one `gh api .../pulls/{number}/reviews --method POST` call and the Step 5 commands. Leave the saved review file untouched: no `posted: true` and no ids. Do not use the "Posted to PR" report. Say where each comment would land (path and line, or the review body) and which event the review would carry.

## Next steps

- `/addressReview`: start fixing the published findings
- `/shipRelease`: ship, if the review found nothing blocking

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/postReview-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`postReview`), `artifacts` (absolute paths: the state file `$AW_DIR/reviews/<pr>.json` it published from), `summary` (one line),
plus `pr` (PR number); `event` (`COMMENT` or `REQUEST_CHANGES`); `comments_posted` (inline comments posted, 0 under `readonly`); `in_body` (findings put in the review body); `skipped` (findings already on GitHub or addressed).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
