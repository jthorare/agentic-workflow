# Thin Orchestrator (shared)

What an orchestrator skill keeps in its own context, and what it sends to a subagent. The rule keeps a multi-hour run
from filling its context with diffs, logs, DOM snapshots and screenshots, then compacting mid-run.
Referenced via: SHARED_DIR pattern (CD2). Fan-out mechanics: `parallel-dispatch.md`. Tiers: `capabilities.md` "Model tiers".

Applies to: `specToProvenPR`, `bugFixOrchestrator`, `shipRelease`, `review`, `addressReview`, `prChampion`, `autoplan`.

## Stays in the orchestrator's context

- Stage and phase state: which step runs, which passed, what comes next.
- Short result files: `handoff.md`, the verdict line of `pack.json` or `summary.json`, a subagent's summary.
- Routing decisions: which lens, which fixer, retry or stop.
- Questions for the user and the final status report.

## Runs in a subagent

Each of these runs in a subagent. The subagent writes its full output to a file under `$AW_DIR/`. It returns the
file's absolute path and a summary of at most 5 lines.

1. Browser driving, DOM snapshots and screenshot checks (`verify-web`, `verify-desktop`, `ui-evidence`). `default` tier.
2. Wide code or log investigation and blame across several files (`rootCause` when an orchestrator calls it, a CI
   failure log). `fast` tier to locate, `default` to diagnose.
3. Reading a whole PR diff for review, and editing code to fix review findings (`review`, `addressReview`).
4. A PR watch loop: polling checks, fixing CI, resolving conflicts (`prChampion`).

## No raw dumps

The orchestrator never prints a whole diff, test log or CI log into its own context. It does one of these:

1. Runs the command through `aw-run -- <command...>` and reads the summary (`capabilities.md`, "Run a command with long
   output").
2. Writes the output to `$AW_DIR/<skill>/<name>` and gives the path to a subagent.

A rule with the case it stops: `gh run view --log-failed` on a red build prints 20k lines. Inline, that is one
compaction. Written to `$AW_DIR/pr-champion/<pr>-ci.log` and handed to a fixer, the orchestrator reads 5 lines.

## The subagent's answer

The brief asks for this shape, and the orchestrator reads nothing else:

```text
verdict: pass | fail | blocked
artifact: <absolute path>
<up to 5 lines: what was found or changed, counts, the next step>
```

The orchestrator opens the artifact only to answer a question the summary leaves open, and then only the lines it
needs (`sed -n`, `rg`), never the whole file.
