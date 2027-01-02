# Longitudinal trend collector

`scripts/collect-longitudinal-trends.mjs` reads local records and prints one JSON object with 30 to 90 day trends and the change over the last 24 hours. It uses no LLM and writes nothing outside a temporary folder. On this repo a run takes about 4 seconds and prints about 11 KB, so a Sindri `command_gate` never cuts its output.

```sh
node scripts/collect-longitudinal-trends.mjs --days 30 --delta-hours 24 --json
```

| Flag | Default |
| --- | --- |
| `--repo DIR` | The working directory |
| `--reviews-dir DIR` | `$AW_DIR/reviews`, or `<state dir>/<owner-repo>/reviews` |
| `--state-dir DIR` | `$AW_STATE_DIR`, or `~/.agentic-workflow` |
| `--sindri-home DIR` | `$AW_SINDRI_HOME`, or `<state dir>/sindri-app` |
| `--days N` | `30` (1 to 365) |
| `--delta-hours N` | `24`. It must fit twice into `--days` |

Exit code `0` means the report is complete or a source was missing (`sources.<name>.status` says which). Exit code `2` is a usage error.

## What it measures

Each `delta` holds `{current, previous, change}`: the last `--delta-hours` against the same length of time before it. A number that can't be known is `null`, never `0`.

| Field | Source and meaning |
| --- | --- |
| `autonomy.sessions` | `view_launches`: started agent sessions of this repo. Session time splits into waiting for the owner, waiting for the heavy lock, and the rest |
| `autonomy.workflowRuns` | `view_workflow_runs` of every repo: ended and failed runs, and `stuck` runs that started over 24 hours ago and still run |
| `autonomy.throughput` | `git log`: commits without merges, merged pull requests, fixes, reverts and hotfixes, per window, half and week |
| `guidance.totals` | `AGENTS.md`, `.agents/rules/*.md` and `skills/*/SKILL.md` at `HEAD`, with growth since the window started (`tokensGrowth`) and in the last period (`tokensChange`). A token is counted as 4 bytes |
| `guidance.oversized` | Files over their limit: 10 KB for `AGENTS.md`, the skill limits of `scripts/check-skill-requires.sh`, and 16,000 bytes for a rule (this report's own line) |
| `guidance.unreferencedSkills` | Skills that no other skill, rule, hook, template or source file names. Docs, tests and lists of all skills don't count |
| `guidance.rules` | Review findings in files that match each rule's globs, per 100 file changes. `stillHigh` needs 10 findings in the second half and a rate at or above the repo's |
| `structuralDrag.directories`, `.files` | Commits, fixes, reverts and review findings, ranked by `log2(1 + commits) * (1 + reverts) * (1 + log2(1 + findings))` |
| `structuralDrag.recurringFailures` | A workflow and error code that failed over a span of more than 7 days and again in the last 7. A workflow whose newer revision replaced the failing one is left out |
| `structuralDrag.heavyWaits` | `heavy-waited.log`: wait times, the most jobs waiting at once, the busiest hour and the worktrees that waited most. `commands` splits the waits by slot pool and kind of command (`solution-build`, `project-test`). Both are `null` for a line of an older `heavy.sh` |

`signals` lists at most 12 findings, high severity first. `signalCount` counts all of them. A signal keeps its `id` between runs, so a workflow can use it for a cooldown.

## Limits of the data

- `heavy.sh` keeps 48 hours of waits. Lock shares exist for the last period and, up to 24 hours long, the one before it. For the whole window they are `null`.
- Nothing records a session that sits idle at its prompt. `workingOrIdlePct` is what remains after the two waits, so it mixes work and idle time.
- Sindri stores when a session last asked the owner, not when the owner answered. The wait runs to the session's end, so `ownerWaitPct` is an estimate: too high after an answer, and blind to earlier questions.
- A session without a repo or folder can't be assigned. `sources.sindri.sessionsWithoutRepo` counts them.
- A review file holds the latest review of a pull request. Its findings carry that date, and a finding that several reviews repeat counts once. `firstHalf` is `null` when the archive covers less than half of that half (`sources.reviews.findingsSince`).
- A revert is a commit whose subject starts as one. Feature names such as "revert watch" don't count.

## Safety

`views.db` is read through `sqlite3 -readonly` and `.backup` into a private temporary folder, which is removed afterwards. This takes no write lock, so Sindri keeps writing. A database over 512 MB is skipped (`too_large`). The collector never opens `ledger.db`.

The output holds repo-relative paths, workflow names and worktree folder names. Review text and error text stay out; only error codes are kept. Waits of other repos are one total without names. The scrubber is the one in [Empirical Friction Collector](empirical-friction.md#sanitization), shared through `scripts/lib/local-signals.mjs`.

## The daily workflow

`templates/workflows/stock/strategic-evolution-v1.yaml` runs the collector every day at 11:00 UTC.

1. It takes the first signal without a live fact in the `strategic-evolution` memory. When there is none, the run ends and no model starts.
2. One agent runs `/first-principles-audit` on that signal. It looks for a 10x speedup, a deletion, a change to agent guidance and a step an agent could finish alone, and writes the best one to `$AW_DIR/research/strategic-<signal id>-<date>.md`.
3. The proposal becomes a card on the board of its lens. The file names the report field to read again, its target and the date.
4. Proposed, duplicate and clean results all write a fact that expires after 14 days. Before the audit, the run writes one that expires after 3 days, so a theme whose run fails doesn't block the others. Only the owner or a workflow can write to that memory.

Without the local embedding model a fact is stored without a vector. If the model comes back within those 14 days, recall can't see that fact and may audit its theme once more. The skill then finds the earlier proposal.

Each proposal file has one card. The same file updates that card. If another card already holds the file, such as one an agent filed by hand, the run uses it unchanged and still starts the cooldown. A new proposal for an old theme gets a new card.
