# Plan lens summary header and delta mode (shared)

Two rules for the five plan lenses (`productReview`, `archReview`, `planDesignReview`, `planDevexReview`, `cso --plan`).
`/autoplan` relies on both. `skills/autoplan/scripts/rounds.sh check` tests every lens file against them.
Referenced via: SHARED_DIR pattern (CD2).

## Summary header (every run)

The review file opens with this block, before the title.
`/autoplan` reads only this block from each lens, so it never loads the full review prose into its own context.

```markdown
---
lens: <the skill name: productReview | archReview | planDesignReview | planDevexReview | cso>
verdict: <PASS | NEEDS_WORK | BLOCKED>
findings: <total> (CRITICAL <n>, HIGH <n>, MEDIUM <n>, LOW <n>)
top: <up to 5 finding ids, worst first, comma separated; "none" when there are none>
prior: <delta mode only: <n> checked (fixed <n>, open <n>)>
---
```

- `verdict` is the same value as the file's last line, `verdict: <PASS|NEEDS_WORK|BLOCKED>`. A mismatch fails the check.
- The counts use the shared severity scale (`severity.md`), after the lens maps its own words (P0, SHIP, REDESIGN) onto it.
- Nothing follows the trailing `verdict:` line, not even a blank note. Prose after it fails the check.

The header holds the same facts as the lens agent's answer to `/autoplan`, the shape in `thin-orchestrator.md` "The subagent's answer". The answer's `verdict:` carries the plan verdict above, `artifact:` is the review file, and the up to 5 lines repeat `findings:` and `top:`. `/autoplan` reads only that answer; it opens the header only when an answer is missing.

## Delta mode (`--prior-findings <path>`, `--diff <path>`)

`/autoplan` passes both flags from round 2 on, together with `--slim`.

- `--prior-findings` is a table of the findings still open for this lens: `| id | severity | location | finding |`.
- `--diff` is `plan.diff`, a unified diff of the plan between the last round and this one.

Read the whole plan for context, but review only two things.

1. **Closure.** Check each prior CRITICAL or HIGH finding against the plan as it is now. Mark it `fixed` only when the plan text now answers it, and cite the line. Otherwise mark it `open` and say what is still missing. Copy prior MEDIUM and LOW rows as `open` unless the diff fixed them.
2. **Regressions.** Raise a new finding only when it cites a changed line in the diff (a `+` or `-` line). A new CRITICAL may cite any line: a missed security hole or data loss still blocks.

Don't raise new MEDIUM or LOW findings on text the diff did not touch. Those findings move the goalposts, and the plan then grows every round.

Write the delta review in this shape, and leave out the lens's full template (diagrams, matrices, checklists):

```markdown
---
<summary header, with the prior: line>
---

# <Lens> delta review: <plan title>

## Prior findings
| id | severity | status | evidence |
|---|---|---|---|
| R1-03 | HIGH | fixed | engineering.md now takes a row lock before the write (diff hunk 2) |

## New findings
<The lens's own findings table, with only rows that pass the regression rule. Empty: the literal line `None.`>

## Verdict
<The lens's usual rule, applied to the open prior rows plus the new rows. One sentence citing the ids.>

verdict: <PASS|NEEDS_WORK|BLOCKED>
```

Keep the prior ids exactly as given (`R1-03`). Give new findings the lens's own ids. `/autoplan` assigns the ledger ids.
