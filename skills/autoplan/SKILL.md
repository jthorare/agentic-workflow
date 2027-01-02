---
name: autoplan
description: "Vet a plan across product, architecture, design, devex, and security lenses in parallel, merging verdicts and disagreements. Not for single-lens reviews."
argument-hint: "[plan-path | plan-dir | system-design packet dir] [--mode mvp|growth|scale|pivot] [--slim] [--revise] [--round N | --fresh] [--committee | --no-committee]"
allowed-tools: Bash(ls *), Bash(SHARED_DIR=*), Bash(bash *), Agent, Read, Write, Edit, Glob, Grep, Skill, AskUserQuestion
---

# Autoplan — Plan Meta-Orchestrator

Fans out five review lenses in parallel against a plan, then consolidates their findings into one decision-ready report. Each run is a numbered round with its own folder; from round 2 on, the lenses review only what changed.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

1. Round 1 sends the whole plan to five subagents in parallel: product, architecture, design, devex and security.
2. A consolidator merges their files into one findings table with stable ids (`R1-01`), names the cross-lens tensions and derives the verdict by rule.
3. `ledger.json` keeps every finding with its status: `open`, `fixed`, `owner-decision` or `wontfix`.
4. Round 2 and later diff the plan against the last round. A lens that passed last round and whose surface the diff didn't touch carries its pass and doesn't run. The others check only two things: did the edits close their open findings, and did the edits break something.
5. `--revise` loops: fix, re-review, stop at 0 open CRITICAL and HIGH, or hand the rest to the owner after 3 rounds.
6. After a PASS, the flagship committee: Claude, Codex and Antigravity each review the plan alone. One CRITICAL or HIGH finding, or one missing reviewer, and the plan does not pass.

`scripts/rounds.sh` does every deterministic part: the round folder, the plan snapshot and its diff, which lenses run, the ledger, the verdict checks, the committee and the round cap. Its tests: `scripts/rounds.test.sh`. Never redo one of those parts by hand.

Autoplan is a thin orchestrator (`_shared/thin-orchestrator.md`): it keeps the round state, the `rounds.sh` output and each subagent's short answer, and nothing else.

## Inputs

- The plan, one of:
  - a plan folder or its `plan.md` (layout: `_shared/plan-layout.md`);
  - another single plan file (a spec);
  - a `/system-design` packet folder, the one holding `packet.json`. The lenses read its pages and cards directly (`_shared/plan-layout.md` "System-design packet"); never export it to a `plan.md` first.
  - plan text pasted into the request: write it to `$AW_DIR/plans/<slug>/plan.md` first (slug from its title: lowercase, hyphens), then use that folder.
- No plan named: auto-discover per `_shared/plan-discovery.md`. Nothing found: stop and ask the user for the plan path.
- `--mode mvp|growth|scale|pivot`: forwarded to `productReview` (its default `mvp` under-reviews growth and scale plans).
- `--slim`: forwarded to every lens (compact reviews). Rounds 2 and later always pass it.
- `--revise`: after each round, apply the fixes and run the next round, up to 3 rounds (Step 8).
- `--committee` / `--no-committee`: turn the flagship committee (Step 6) on or off. It is on by default for a `/system-design` packet and off for every other plan. A later round keeps the choice of the round before it.
- `--fresh`: a full review of every lens, ignoring the last round. `--round N`: reopen round N when it never finished (a crash mid-round).

Where things go (`rounds.sh paths <plan>` prints them):

| Plan | Root (ledger, latest review) | Round folders |
|---|---|---|
| plan folder or `plan.md` | `$AW_DIR/plans/<folder name>/` | `<root>/rounds/r<N>/` |
| other single file | `$AW_DIR/plans/<file name without .md>/` | `<root>/rounds/r<N>/` |
| `/system-design` packet | `<packet>/reviews/` | `<packet>/reviews/r<N>/` |

## Steps

1. **Open the round.** Resolve the plan per Inputs, then run one block:

   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   source "$SHARED_DIR/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/autoplan"
   bash "$SHARED_DIR/require-scripts.sh" "$S" scripts/rounds.sh scripts/committee.sh || exit 3
   bash "$S/scripts/rounds.sh" start "<plan>"          # add --fresh, --round N, --committee or --no-committee when given
   ```

   If the block ends at the `require-scripts.sh` line (exit 3), the toolkit checkout is older than this skill. Stop: dispatch no lens, quote the lines it printed and go to the [Result block](#result-block) with them as the `summary`.

   It prints `round=`, `round_dir=`, `root=`, `kind=`, `diff=` (round 2 and later), `surfaces=`, `growth=`, `committee=` and one line per lens: `lens <name> run|carry (<reason>) output=<path> [prior=<path>]`. Keep these lines; the next steps use them. When `plan/tasks.json` exists in the packet or plan folder, `rounds.sh start` also runs mission stage-plan lint (`lint_mission.py`) and exits 1 if the stage graph has a cycle, unknown dependency, concurrent write-scope overlap, or any stage missing deterministic `proofOfCompletion.objective` criteria — fix those before dispatching lenses. Exit 1 also means round N already finished: start the next one.

2. **Dispatch in parallel** one subagent per `run` lens, per `_shared/parallel-dispatch.md` (one batch, never one after another; each entry names its tier, rule 6). A `carry` lens gets no subagent. Each agent gets the plan path and the `output=` path from its line, and writes nowhere else.

   | Lens | Tier | Prompt: "Invoke the `<skill>` skill with ..." |
   |---|---|---|
   | `productReview` | `(tier: default)` in round 1, `(tier: fast)` in round 2 and later | `--plan <plan> --output <output>`, plus `--mode <mode>` when given |
   | `archReview` | `(tier: strong)` | `--plan <plan> --output <output>` |
   | `planDesignReview` | `(tier: fast)` | `--plan <plan> --output <output>` |
   | `planDevexReview` | `(tier: fast)` | `--plan <plan> --output <output>` |
   | `cso` | `(tier: strong)` | `--plan <plan> --output <output>` |

   - Add `--slim` to every prompt when given.
   - A line with `prior=` (round 2 and later): add `--prior-findings <prior> --diff <diff> --slim`. The lens then runs its delta mode (`_shared/plan-delta.md`).
   - Pass `plan.diff`, `prior-<lens>.md` and `ledger.json` by absolute path only (`_shared/parallel-dispatch.md` rule 7). `rounds.sh` already wrote them under the root. Never read `plan.diff` into your own context or paste it into a prompt; the lens reads the file itself.
   - End every prompt with: "Answer only in the shape of `_shared/thin-orchestrator.md` 'The subagent's answer': `verdict: <PASS|NEEDS_WORK|BLOCKED>`, `artifact: <output>`, then up to 5 lines with the counts and the top ids."
   - Packet: add "This is a /system-design packet: read doc.md, tdd.html, prs/pr-*.md, product-design.html, status.md, and plan/tasks.json + plan/mission.json + plan/decisions.json when present."
   - Stage graph check (when `plan/tasks.json` exists): tell every lens to read the stage graph (`plan/tasks.json`, waves, `writeScope`, and each stage's `proofOfCompletion`). A dependency cycle, an unknown dependency, a concurrent write-scope overlap not listed in `missions.sharedFiles`, or any stage missing deterministic `proofOfCompletion.objective` criteria (command, test suite, benchmark budget, or real-app verification `pack.json` at HEAD) is a blocking finding (HIGH or CRITICAL).
   - Add to the `archReview` prompt: "Schema check: every new table must say why a column (usually a foreign key) on an existing table can't hold it. A new table without that reason is a finding. Source check: every number, limit and rule in the plan must carry `owner decision (<where>)` or `agent default`; list each untagged one as a finding, to move to open questions." In delta mode both checks cover only the changed lines. When the plan has a state machine, protocol or concurrency, the archReview agent runs the formal check itself; autoplan does not run it again.
   - Add to the `archReview` and `productReview` prompts: "Proof-criteria audit: a PR with no objective before->after or invariant check is a HIGH finding. A PR that uses subjective visual sign-off as its objective gate is a HIGH finding. Post-ship audit: the plan must name the live flow it will drive end to end and at least one latency, memory, build-time or token number to measure before the first PR and after the last. A missing one is a HIGH finding." In delta mode it covers only the changed PRs, and the audit check always runs.

3. **Check each lens file** the moment its agent returns:

   ```bash
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/autoplan"
   bash "$S/scripts/rounds.sh" check "<output>" --lens <name>
   ```

   - Exit 0 prints `verdict=<V>`.
   - Exit 1 names what is wrong: no summary header, no trailing `verdict:` line, or the two disagree. Send that lens agent back once with the message: "Fix only the summary header and the last line, per `_shared/plan-delta.md`." A second failure stays: the round records that lens as `INVALID`.
   - A missing or empty file is a named failure (`MISSING`). Never fill in findings from memory for a lens whose file is missing.

4. **Consolidate in a subagent.** **Spawn a subagent** (tier: default) to write `<round_dir>/consolidated-review.md`. Give it the absolute paths of the round folder and `<root>/ledger.json` (when it exists), and the template below. It answers in the `_shared/thin-orchestrator.md` shape with the consolidated file as the artifact. You keep only the lens answers, the consolidator's answer and the `finish` output (`_shared/thin-orchestrator.md`); the full lens prose stays in the subagent.

   Rules for the consolidator:
   - **Ids.** A finding already in the ledger keeps its id. A new finding gets `R<N>-<nn>` (`R2-01`, `R2-02`). Lens-local ids (`A-3`, `P1`) go in the finding text, never in the id column.
   - **Normalized findings** lists every finding still open after this round: new ones, and prior ones a lens marked `open`. A carried lens's open MEDIUM and LOW rows stay in the ledger and need no row.
   - **Ledger updates** lists every prior id whose status changed this round, with the lens's evidence as the note.
   - **Verdict** comes from the rule, never judgment: any open CRITICAL gives BLOCKED; any open HIGH, or a MISSING or INVALID lens, gives NEEDS_WORK; otherwise PASS.

   ```markdown
   # Consolidated Plan Review — <feature>

   **Plan:** <path> · **Round:** <N> (diff vs r<N-1>, or "full review") · **Reviewed:** <ISO date>
   **Lenses applied:** <the lenses that ran> · **Carried:** <the carried lenses, or "none">

   ## Normalized findings
   <Schema per `_shared/severity.md`. Map each lens's words via its legacy table (P0→CRITICAL, P1→HIGH).
   Dedupe across lenses: keep one row and list every raising lens in the lens column. Empty: the literal `None.`>
   | id | severity | lens | location | finding | recommended fix |
   |---|---|---|---|---|---|

   ## Ledger updates
   <Round 2 and later. Empty: the literal `None.`>
   | id | status | note |
   |---|---|---|

   ## Top tensions (cross-lens)
   <Numbered list. Each item: short title, the lenses in tension, the two finding ids in tension, the trade-off,
   the recommended resolution. Floor: at least 1 tension for every pair of lenses that both produced HIGH-or-worse
   findings. A HIGH-producing pair with no real tension gets the line "No tension between <lens A> and <lens B>:
   <reason>." An empty section without these lines is invalid.>

   ## Per-lens highlights
   ### Product
   - Top wins: <bullets>
   - Top gaps: <bullets>
   - File: `<round_dir>/product-review.md`
   ### Architecture / Design / Devex / Security
   <same shape each; a carried lens: "Carried: passed in r<M>, surface unchanged.">

   ## Recommended next actions
   1. <action> — <why> — <which lens raised it>
   2. <action> — <why> — <which lens raised it>
   3. <action> — <why> — <which lens raised it>

   ## Lens status
   | Lens | File | Status |
   |---|---|---|
   | Product | product-review.md | <its verdict> / CARRIED-PASS (unchanged surface) / MISSING / INVALID |
   | Architecture | arch-review.md | … |
   | Design | design-review.md | … |
   | Devex | devex-review.md | … |
   | Security | security-review.md | … |

   ## Overall verdict
   <One sentence citing the driving finding ids, then the literal final line, with nothing after it:>
   verdict: <PASS|NEEDS_WORK|BLOCKED>
   ```

5. **Finish the round:**

   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   source "$SHARED_DIR/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/autoplan"
   bash "$S/scripts/rounds.sh" finish "<plan>" <N>
   ```

   - It checks the trailing `verdict:` line and checks that the verdict matches the rule over the open findings and lens statuses. It checks the ids, then writes `ledger.json` and copies the review to `<root>/consolidated-review.md`.
   - Exit 0 prints `verdict=`, `open_critical=`, `open_high=`, `open_medium=`, `open_low=` and `lens <name> <status>` lines. A last line `next=committee` means the plan is not through yet: do Step 6.
   - Exit 1 names each problem and writes nothing. Send the consolidator back with those lines, then run `finish` again. Fix the table or the verdict to what the rule gives. Never edit the verdict to silence the check.

6. **Committee (only when `finish` printed `next=committee`).** Run the three reviewers, then merge them. A run takes up to 30 minutes, so start the first command with **Watch in the background** and go on when it ends. Details: `references/committee.md`.

   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   source "$SHARED_DIR/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/autoplan"
   bash "$S/scripts/rounds.sh" committee run "<plan>"      # one 'reviewer' line each: output=<file> or DROPPED OUT: <why>
   bash "$S/scripts/rounds.sh" committee finish "<plan>"   # verdict=, critical=, high=, dropouts= and the reviewer lines
   ```

   - The run's verdict is now the one `committee finish` printed. Until it prints PASS, the plan has not passed.
   - A dropout: run that reviewer once more with `committee run "<plan>" --only <claude|codex|agy>`, then `finish` again. A second dropout stands. Name the reviewer and the reason in the report.
   - Never write, repair or replace a review yourself, and give no reviewer a hint about what another one found.

7. **Report.** Print the 5-line lens status (from the `lens` lines of `finish`), the three `reviewer` lines when the committee ran, the overall verdict, the open counts and the top 3 next actions.

8. **Revise (`--revise` only).** Note the round this run started at as `N0`, then loop:

   1. Ask the script whether to go on. The last line it prints is the decision.

      ```bash
      SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
      source "$SHARED_DIR/repo-slug.sh"
      S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/autoplan"
      bash "$S/scripts/rounds.sh" converge "<plan>" --start <N0>
      ```

   2. `stop pass` (0 open CRITICAL and HIGH, and the committee passed when it is on): stop. List the open MEDIUM and LOW findings as optional notes for whoever builds the plan.
   3. `stop cap` (3 rounds and blockers remain): stop. **Ask the user** once, a numbered list with one item per open CRITICAL and HIGH finding: id, finding, recommended fix. Don't start round 4.
      - `committee`: the lenses passed and the committee has not run. Do Step 6, then ask the script again.
      - `stop dropout`: only a missing reviewer stands in the way, and no edit of the plan fixes that. Stop and name it.
   4. `continue`: sort each open CRITICAL and HIGH finding, the committee's (`C<N>-<nn>` in `committee-review.md`) too, into one of two lists.
      - Technical fixes: a wrong path, a validator error, a missing lock or fence, a schema or migration mistake. The plan text alone settles them.
      - Owner decisions: scope, product trade-offs and the cross-lens tensions.
   5. Owner decisions: **Ask the user** once, a numbered list, before you change anything. Record each answer with `rounds.sh mark`, in a block opened like the one above.
      - The answer accepts the finding as it stands: run `rounds.sh mark "<plan>" <id> owner-decision "<answer>"`.
      - The answer drops the finding: run `rounds.sh mark "<plan>" <id> wontfix "<answer>"`.
      - The answer changes the plan: add it to the fix list.
      - A committee finding has no ledger row, so `mark` doesn't take it. Write the answer into the plan as an owner decision: the next committee then reads it as settled.
   6. Apply the fix list.
      - A plan folder or file: **Spawn a subagent** (tier: default) as the reviser. Brief: apply each fix in place; rewrite, don't append. Replace the superseded text and delete text the fix makes dead. Add no "changes in round N" section or changelog to the plan. Touch only the sections the findings name.
      - A packet: **Invoke skill `system-design`** in its Revision mode with the packet folder and the fix list (ids, fixes, owner answers). Never edit `packet.json` or `doc.md` by hand; `write_packet.py` writes them.
   7. Go back to Step 1 without `--fresh`. When `start` prints `warn: the plan grew`, send the reviser back to cut the plan before Step 2.

   Without `--revise`, the run stops after Step 7.

## Outputs

- Root (see Inputs): `ledger.json` and `consolidated-review.md`, the copy of the latest round's review.
  After a committee also `committee-review.md` and `committee/{claude,codex,agy}.md`.
- Round folder `r<N>/`:
  - `plan-snapshot/`: a copy of the plan files; `plan.diff` against the last round (round 2 and later);
  - `surfaces.txt` and `lenses.tsv`: the touched surfaces and the run or carry plan;
  - `prior-<lens>.md` per rerun lens, the reviews of the lenses that ran, and `consolidated-review.md`.

## Next steps

- If the overall verdict is **not BLOCKED**, and **PASS** when the committee is on: `/specToProvenPR <plan>`. It hands the vetted plan to staged implementation; the ledger and the latest review sit in the root.
- If **BLOCKED** and you ran without `--revise`: fix the CRITICAL findings (edit the plan, or re-run `/officeHours`), then re-run `/autoplan`. It opens the next round and re-reviews only the diff.
- `/design-shotgun` when the design lens recommends visual exploration.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/autoplan-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=autoplan`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`autoplan`), `artifacts` (absolute paths: the root `consolidated-review.md`, the round's `consolidated-review.md` and each lens review written this round), `summary` (one line),
plus `feature_dir` (absolute path of the root); `round` (the last finished round, a number); `ledger` (absolute path of `ledger.json`); `verdict` (`PASS | NEEDS_WORK | BLOCKED`, the `verdict=` line `rounds.sh finish` printed for the last round, never retyped from the report; with the committee on, the `verdict=` line of `committee finish`, and NEEDS_WORK when the lenses passed but the committee never finished); `lenses` (object: lens name to its status from the `lens` lines of `finish`: a verdict, `CARRIED-PASS`, `MISSING` or `INVALID`); `committee` (object: `claude`, `codex` and `agy` to the status in the `reviewer` lines; `{}` when it did not run).

The block is the result file's JSON copied unchanged, never retyped from memory: the same keys and the same absolute paths (Read the file back if it is no longer in view). Its shape:

```aw-result
{ "skill": "autoplan", "artifacts": ["<absolute root consolidated-review.md path>", "<absolute round consolidated-review.md path>", "<absolute path of each lens review written this round>"], "summary": "<one line>", "feature_dir": "<absolute root path>", "round": 2, "ledger": "<absolute ledger.json path>", "verdict": "PASS | NEEDS_WORK | BLOCKED", "lenses": { "<lens>": "<its verdict, CARRIED-PASS, MISSING or INVALID>" }, "committee": { "<reviewer>": "<its verdict, MISSING or INVALID>" } }
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
