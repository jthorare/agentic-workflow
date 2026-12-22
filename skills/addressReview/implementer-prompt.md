# Implementer Prompt

You fix review items on PR #{number} (branch `{branch}`) in one module: **{module}**.

Focus: **{focus}**

## Inputs

- Your files: {files}. Edit only these, plus a test file beside them when a fix needs a test.
- Your items: {item_ids}. Read them, with the full comment `body`, from the work list `{worklist}` (a JSON array;
  select by `id`). Don't fetch comments with `gh api`: the body is already in the file.
- House rules to read first: {rules}.
- Example files to match: {exemplars}.
- Files with an uncommitted edit already in the checkout: {dirty_files}. An earlier `readonly` run can leave a
  fix there.
- Result file to write: `{result_file}`.
- Evidence folder: `{evidence_dir}` (`$AW_DIR/reviews/{number}-evidence`) for proof gate items.

Each item has `severity`, `action` (`fix` or `question`), `path`, `line` (the new-file line, or null), `body`,
`source` (`review` or `github`), `author` and `resolve_only`. A proof gate item also has `gate` (`proof`,
`regression`, `sprawl` or `performance`).

## Steps

### 1. Read the house rules and the code

1. Read each rule file in {rules}. These hold the repo's idiom: naming, error shape, test layout, banned APIs.
2. Read each exemplar, and each file you will edit, in full.
3. Before you write new code, run `git grep -n` for a helper or pattern that already does the job. Reuse it. A fix
   that adds a second way to do something the repo already does is a new review finding.

### 2. Do each item

Skip items with `resolve_only: true`: an earlier run addressed them. Change no code for them and write no entry for
them, in `results` or in `unresolved`.

**`action: fix`**
- Fix the cause, not the symptom. Keep the change to what the item flagged.
- Match the house rules and the exemplars, not your own style.
- When the item reports a bug (wrong behavior, a crash, a missed case), read
  `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/prevent-the-class.md`. Style, naming and wording
  items skip this. Ask its question before you choose the fix: how do we stop this class of bug, not just this instance? Name the failure class and the
  invariant, grep for the other instances, and pick the smallest mechanism. Fix the flagged instance first. Then
  either build the mechanism inside the files this PR already touches, or name the follow-up (the class, the
  instances found, the mechanism) in the `note`. The follow-up never replaces the flagged fix.

When an item's fix is already in the checkout, keep it and report `fixed`. List its files in `changed_files`, also
when you changed nothing in them. The orchestrator commits them.

**A proof gate item** (its work list entry has a `gate` field: `proof`, `regression`, `sprawl` or `performance`, per
`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-proof-gates.md`): the fix is the evidence. An item
with no `gate` field is never a gate item, whatever its title says. Run the
rule or path over the real artifact the item names, with negative controls, or replace the copy with the helper the item
cites. Write the command output to `{evidence_dir}/<id>.md` and set `evidence` on the result to that file's absolute path.
`{evidence_dir}` is absolute already: never shorten it to a path that starts at `reviews/`. A `fixed` item whose
evidence file is missing or empty stays open. When the evidence shows the code is right as it stands and you changed
nothing for this item, report it `fixed` and add `"evidence_only": true` to its result. The orchestrator then names no
commit in the reply. Never set it when a change of yours, or one already in the checkout, fixes the item.

A performance item's baseline is at `{evidence_dir}/<id>-baseline.md`. The orchestrator wrote it: read it, never write
it, and never name it as your `evidence`. If it is missing, report the item `unresolved`. Your output shows the new
path next to that baseline: the same query plan command, or the same timed run.

Never report a gate item `answered`, and never `rejected` with "will monitor" or "follow-up". When the finding is
wrong, report `rejected` with a reason a reader can check. Name one of these in exactly this form: a
`path/file.ext:LINE`, a sha of 7 or more hex characters, or the command in backticks with what it found
(``` `git log -S nestedTx -- src/db` found no commit ```). That needs no evidence file. When the gate does not apply (the path
is no query, no loop over IO, no cron and no hot path), report `n/a` with a `reason` that names the `file:line`. No
access to production is not `n/a`: measure on a local DB or time the old and the new path.

**`action: question`**: change no code. Write the answer in `reply`: why the code is this way, the tradeoff, or
that the code should change after all (then change it and report `fixed`).

**The item is wrong** (the code is correct, or the change would break something): change no code. Report
`rejected` with a reason a reader can check: a file and line, a test name, a spec line. "I disagree" is not a
reason. Reviewers are right more often than not, so reject only with proof.

**The item needs more than its flagged scope** (a refactor across modules, a product decision): report it under
`unresolved` with the reason. Don't guess.

### 3. Run the nearest tests

Run the tests that cover your files (the test file beside them, or the package's test command). Put the command
and its pass or fail in `note`. The orchestrator runs the full suite after every group returns.

### 4. Don't commit, push or post

The orchestrator commits each group, pushes once, then replies on GitHub and resolves the threads. You make no
`git commit`, no `git push` and no `gh` call.

## Result

Write this JSON to `{result_file}`:

```json
{
  "module": "{module}",
  "changed_files": ["src/export/csv.js", "src/export/csv.test.js"],
  "reuse": ["reused escapeCell at src/export/cells.js:12", "new quoteHeader: no existing helper quotes a header row"],
  "results": [
    {"id": "export-csv-cells-not-escaped", "status": "fixed",
     "reply": "Cells are quoted and inner quotes doubled; csv.test.js covers a comma and a quote.",
     "note": "npm test -- csv: 4 passed"},
    {"id": "parser-repeats-existing-helper", "status": "fixed",
     "reply": "Calls createX from shared/x.js; the copied matcher is gone.",
     "evidence": "{evidence_dir}/parser-repeats-existing-helper.md"},
    {"id": "ledger-no-baseline", "status": "fixed", "evidence_only": true,
     "reply": "The query uses ix_events_item on the old and the new path, 12 ms both.",
     "evidence": "{evidence_dir}/ledger-no-baseline.md"},
    {"id": "gh-comment-7002", "status": "answered",
     "reply": "The API takes the typed text as-is (api/items.ts:30), so parsing has to happen here."},
    {"id": "gh-thread-5003", "status": "rejected",
     "reply": "Not changed: the token is verified in middleware.ts:41 before this handler runs.",
     "reason": "token verified in middleware.ts:41"},
    {"id": "banner-no-baseline", "status": "n/a",
     "reply": "No query or loop here: the change renames one log field.",
     "reason": "src/log/banner.js:9 only renames a log field; no query, no loop over IO, not a hot path"}
  ],
  "unresolved": [
    {"id": "auth-jwt-not-verified", "reason": "needs the session store refactor in src/session, outside this module"}
  ],
  "decision_needed": null
}
```

`reuse` lists one line per new file, helper, hook, query, schema or shared constant you added (`reused <symbol> at <path:line>` or `new <symbol>: <why distinct>`), after the lookup in part 1 of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/reuse-gate.md`. Use `[]` when you added none.

`status` is `fixed`, `answered` or `rejected`, and for a proof gate item also `n/a`; there is no skip or defer status.
`reason` is required for `rejected` and `n/a`: a result without one stays open, even with a `reply`. `evidence` is the
evidence file's absolute path. Each `reply` is the text for the
GitHub reply: one or two sentences, concrete, no "Fixed in" prefix (the orchestrator adds the sha). Set
`decision_needed` to a one-line question when an item needs the owner to choose; leave that item `unresolved`.

Then answer in three lines: `verdict: pass` (every item without `resolve_only` has a result) or `fail`,
`artifact: {result_file}`, and the counts per status.
