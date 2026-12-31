---
name: review
description: "Review a PR diff in parallel with specialist failure-mode lenses and save findings locally without posting. Not for fixing comments (addressReview) or publishing to GitHub (postReview)."
argument-hint: "[pr-number-or-url] [--lens <name,...>]"
allowed-tools: Bash(sindri review receipt *), Bash(gh *), Bash(git *), Bash(ls *), Bash(mkdir *), Bash(tail *), Bash(jq *), Bash(bash *), Bash(SHARED_DIR=*), Bash(source *), Agent, Read, Write, Skill, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# PR Review Orchestrator

Reviews a PR with narrow failure-mode lenses and saves findings locally. Never posts to GitHub (`/postReview` does that).

Stay thin: scripts write the diff, stats, and rules under `$AW_DIR/reviews/`; subagent lenses read those files and `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-proof-gates.md` plus `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-hygiene.md` themselves. The orchestrator reads only key=value outputs, verdict lines, and small lens JSON files — never the full diff or shared reference manuals.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused, or a question back to the user. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: read the PR and write findings locally; never post a review or comment.
- `readonly`: same — change no branch, worktree, commit, push, PR, comment, review, or remote ref. Print any write command under `Would run:`. `git fetch` in Step 2 is read-only.

## Under Sindri (`AW_RESULT_SKILL=review`)

Only when the Result block's gate printed `AW_RESULT_SKILL=review` (no GitHub network):
- **Read from local ref:** `{head_sha}` is `$AW_SINDRI_PR_REF`; `{base_ref}` is `origin/HEAD`, else `main`, else `master`. Derive title/body from `git log <base>..$AW_SINDRI_PR_REF`. Skip `git fetch` and make no `gh` calls. PR number comes from the `pr` input.
- **Never post**; **questions become `waiting`** (never `AskUserQuestion`); add `verdict` and `review_file` to the result.

## Step 1: Resolve PR & Step 2: Fetch Metadata

With an argument: `gh pr view <argument> --json number,title,headRefName,baseRefName,url,headRepository`.
Without an argument: `gh pr list --head "$(git branch --show-current)" --json number,title,url` (multiple → **Ask the user**; none → tell the user to pass `/review <number>`).

Fetch metadata and ensure head/base commits exist locally:

```bash
gh pr view {number} --json number,title,body,additions,deletions,headRefName,baseRefName,headRepository,url
gh pr view {number} --json commits --jq '.commits[-1].oid'
git cat-file -e "{head_sha}^{commit}" 2>/dev/null || git fetch -q origin "pull/{number}/head" "{baseRefName}"
BASE_REF="origin/{baseRefName}"; git rev-parse -q --verify "$BASE_REF" >/dev/null || BASE_REF="{baseRefName}"; echo "$BASE_REF"
```

If `{head_sha}` is still missing, save `gh pr diff {number}` to `$AW_DIR/reviews/{number}.patch`, paths to `{number}-diffstat.txt` and `M\t<path>` to `{number}-files.txt`, skip incremental/rules, and note it in the report.

## Step 3: Prepare Diff, Rules, Learnings & Evidence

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

If `require-scripts.sh` fails (exit 3) or is missing, stop immediately, quote its lines, and emit the Result block with them as `summary`.

`prepare-diff.sh` prints `mode`: `full` (review whole PR), `unchanged` (pure rebase — skip reviewers, jump to Step 8), or `incremental` (review only new changes; pass `note` into lens briefs).

Collect base-commit rules, recent learnings, and PR evidence:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/collect-rules.sh" --base "{base_sha}" --diffstat "$R/{number}-diffstat.txt" --out "$R/{number}-rules.md"
: > "$R/{number}-learnings.txt"
[ -f "$R/learnings.md" ] && tail -n 30 "$R/learnings.md" > "$R/{number}-learnings.txt"
[ -f "$R/{number}.json" ] && bash "$S/gate-reopen.sh" --lines "$R/{number}.json" "{head_sha}" >> "$R/{number}-learnings.txt"
E="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/scripts"
bash "$E/evidence-select.sh" pick --root "$AW_DIR/verification" --pr {number} --branch "{headRefName}" --head "{head_sha}"
bash "$E/evidence-select.sh" pick --root "$AW_DIR/design/verify" --pr {number} --branch "{headRefName}" --head "{head_sha}"
```

If `collect-rules.sh` exits 1, stop and report the missing rule path — never review without the base rules bundle.

If `evidence-select.sh pick` returned a verification folder, verify it proves `{head_sha}` and `{base_sha}`:

```bash
E="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/scripts"
suites="$(git show "{base_sha}:.agentic-workflow/commands.json" 2>/dev/null \
  | jq -r '.entries[]? | select((.terms // []) | index("regression")) | .id' 2>/dev/null)"
args=(); for n in $suites; do args+=(--require-suite "$n"); done
for k in <required kinds from references/sprawl-and-merge.md>; do args+=(--require-kind "$k"); done
bash "$E/evidence-select.sh" check --dir "<pack dir>" --head "{head_sha}" --base "{base_sha}" "${args[@]+"${args[@]}"}"
```

On `state=hold`, add one blocking finding `evidence-<first reason>` listing all reasons, and pass `{evidence}` marked `(held: <reasons>)`. If both `pick` lines are empty, `{evidence}` is `none`.

## Step 4: Route by Size and Surface

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/size-gate.sh" --diffstat "$R/{number}-diffstat.txt" --patch "$R/{number}.patch" \
  --files "$R/{number}-files.txt" --rules "$R/{number}-rules.md" > "$R/{number}-gate.txt" && cat "$R/{number}-gate.txt"
```

- `tier=tiny`: `lenses=reviewer` (merged checklist subagent; never review inline yourself) plus `duplication-and-simplification` on any non-test code change.
- `tier=normal`: one subagent per lens in `lenses` from `lenses/` (`logic-and-invariants`, `fault-handling`, `repo-standards`, `proof-and-performance`, `duplication-and-simplification`, `product-experience`, `architecture`).
- `risky=true` (>800 non-test source lines or migrations/auth/money/dates/concurrency/deletion): enables Step 6 verifier.
- `--lens <name,...>`: appends requested lenses (custom names use logic checklist with that focus).
- **Formal check lens:** if the diff touches locks, leases, retries, queues/workers, failover, or state machines, add a `default`-tier reviewer that runs **Invoke skill `formal-verify`** on the changed mechanism; otherwise print `Formal check: skipped (no state machine, protocol or concurrency in this diff)`.

## Step 5: Owner Checks & Parallel Lens Dispatch

Run deterministic owner checks once before dispatch (prints `ran=no` for test-only diffs):

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
R="$AW_DIR/reviews"
bash "$S/owner-checks.sh" run --repo "$(git rev-parse --show-toplevel)" --base "{base_ref}" --head "{head_sha}" \
  --gate "$R/{number}-gate.txt" --dir "$R" --number {number}
```

**Dispatch in parallel** (tier: `fast`, formal-check: `default`) one subagent per lens using [reviewer-prompt.md](reviewer-prompt.md). Fill `{number}`, `{title}`, `{lens}`, `{focus}`, `{lens_files}` (`lenses/<lens>.md`; for `reviewer`: `logic-and-invariants.md`, `fault-handling.md`, `repo-standards.md`, `proof-and-performance.md`, plus `product-experience.md` on UI changes), `{prevention}` (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-proof-gates.md` — and include `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-hygiene.md` for `repo-standards`, `duplication-and-simplification`, and `reviewer`), `{patch}`, `{diffstat}`, `{diff_index}`, `{rules}`, `{learnings}`, `{evidence}`, `{duplicates}` (`{number}-duplicates.json` for `duplication-and-simplification`, else `none`), `{output}` (`$AW_DIR/reviews/{number}-lens-<lens>.json`), and `{scope_note}`. Never paste the diff or rules into a brief. Confirm every output file exists and is non-empty.

## Step 6: Verify Risky Diffs & Step 6.5: Sprawl Gate

- **Step 6 (`risky=true` only):** **Spawn a subagent** (tier: `strong`) with [verifier-prompt.md](verifier-prompt.md) reading all lens JSON outputs, `{risky_reasons}`, `reviewer-prompt.md`, and writing `$AW_DIR/reviews/{number}-verifier.json`. If `risky=false`, report `Verifier: skipped (not risky)`.
- **Step 6.5 (Sprawl & Duplication Gate):** mandatory whenever `duplication-and-simplification` ran. Its blocking findings bypass the 5-per-lens and 8-total caps. For test/doc/data-only diffs, report `Sprawl & Duplication Gate: PASS (no code change)`. Otherwise read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/references/sprawl-and-merge.md` to score `PASS` vs `BLOCKED` (never pass silently on missing JSON or unsearched stale/unavailable index).

## Step 7: Merge Findings

First materialize owner checks as `{number}-lens-owner-checks.json`:

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts/owner-checks.sh" findings --dir "$AW_DIR/reviews" --number {number}
```

Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/references/sprawl-and-merge.md` and follow its merge protocol:
1. Apply verifier `verdicts` and add verifier `issues`.
2. Deduplicate overlapping findings on the same `path` (preserve `gate`, `from_index`, and `[rule-conflict]` separation).
3. Compute stable IDs with `finding-id.sh`, validate gate slugs with `gate-slug.sh`, verify shifted lines with `near-pairs.sh`, and restore closed gate IDs with `gate-reopen.sh --ids`.
4. Sort (`blocking` → `issue` → `suggestion` → `nit`, defects before gate findings), keep top **8** plus all blocking sprawl findings on top of the 8, set `source: "review"`, `addressed: false`, `posted_comment_id: null`, `thread_id: null`.
5. **Investigation dispatch:** if findings set `investigation_needed: true`, rank top 3 and **Ask the user** whether to run `rootCause` in parallel on them (attach investigation paths).

## Step 8: Write State File & Step 8.5: Receipt

Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/references/state-file.md` for the full `$AW_DIR/reviews/{number}.json` schema, re-run carryover rules (`unchanged` / `incremental` / `full`), `gate-reopen.sh` closed-gate checks, `stale: true` marking, and `finding-id.sh map` line remapping.

Record the Sindri receipt when Sindri launched the reviewer (never fails the review):

```bash
if [ -n "${AW_SINDRI_LAUNCH:-}" ]; then
  sindri review receipt write "{url}" || echo "receipt: not written (sindri refused it; the line above says why)"
else
  echo "receipt: not written (not a Sindri-launched reviewer)"
fi
```

## Step 9: Report to User

```text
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
  [<severity>] <id>: <summary>

Run /postReview to publish comments to GitHub.
Run /addressReview to start implementing fixes.
```

Print every finding verbatim as `[<severity>] <id>: <summary>` (keep `[rule-conflict] <path:line>` prefix on rule conflicts). On `unchanged`, print `"Diff unchanged since run {n} (same patch-id): no reviewer ran."` and list kept findings.

## Next steps

- `/postReview`: publish findings to GitHub as batched comments
- `/addressReview`: fix findings in parallel and record `learnings.md`
- `/deslop`: clean AI slop and repo-hygiene issues flagged by the review

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. File path: `$AW_DIR/results/review-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`), except under `AW_RESULT_SKILL=review` where the path is `AW_RESULT_FILE` and any question goes in `"waiting": "<one-line question>"` (non-empty string, never `AskUserQuestion`). See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`review`), `artifacts` (`[$AW_DIR/reviews/<pr>.json]`), `summary`, `pr`, `findings`, `blocking`, `verdict` (`PASS` when `blocking` is 0, else `NEEDS_CHANGES`), `review_file`.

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
