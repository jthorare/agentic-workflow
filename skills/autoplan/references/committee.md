# The flagship committee

Three flagship models on three harnesses read the plan after it passed the five lenses. `/autoplan` Step 6 runs them.

| Reviewer | Program | Default model | Change it with |
|---|---|---|---|
| `claude` | `claude -p`, reading tools only | `opus` | `AUTOPLAN_COMMITTEE_CLAUDE_MODEL` (for example `fable`) |
| `codex` | `codex exec --sandbox read-only` | `gpt-6.3-astra` | `AUTOPLAN_COMMITTEE_CODEX_MODEL` |
| `agy` | `agy --mode plan --sandbox` | the first `neon-high` model that `agy models` lists | `AUTOPLAN_COMMITTEE_AGY_MODEL` |

Each reviewer has 30 minutes (`AUTOPLAN_COMMITTEE_TIMEOUT`, in seconds). They run at the same time, and each one uses its own subscription.

## Blind and read-only

- The prompt tells no reviewer what a lens or another reviewer said, and tells it to open nothing else in the review folder.
- A reviewer answers in text. `committee.sh` writes the file.
- The reviewers read the round's `plan-snapshot/`. When the plan changed since the round passed, `run` and `finish` exit 1: start a new round.

## Files

- `<root>/committee/{claude,codex,agy}.md`: the reviews. `<name>.run` holds the model and the reason for a dropout. `<name>.log` is what the program printed.
- `<root>/committee-review.md`: the reviewers, the dropouts, all findings (`C<round>-<nn>`), the disagreements and the verdict.
- `r<N>/committee/` and `r<N>/committee-review.md`: the copies that stay. The next `start` removes the ones in the root.
- `ledger.json`: the verdict and each reviewer's status, in that round's `committee`.

## The verdict

`committee finish` derives it. Never edit it.

1. Any CRITICAL finding, or a reviewer that says BLOCKED: `BLOCKED`.
2. Any HIGH finding, a reviewer that says NEEDS_WORK, or a dropout: `NEEDS_WORK`.
3. Three valid PASS reviews: `PASS`.

A dropout is a reviewer with no file (`MISSING`) or with a file that fails its check (`INVALID`). Two PASS reviews and a dropout are not a PASS.

## After a dropout

1. Read the reason in the output: not installed, out of usage, out of time, or a malformed review.
2. Run that one again, once: `rounds.sh committee run "<plan>" --only <name>`. Then run `committee finish` again.
3. Still missing: stop, and name the reviewer and the reason to the person. Never write a review in its place, and never ask another model to stand in.
