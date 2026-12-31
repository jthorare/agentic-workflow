---
name: specToProvenPR
description: "Use when an approved spec or design doc has to ship as staged pull requests, one per phase, and each stage must be seen working in the real app before its PR opens, or when someone offers green tests as proof. Plans, hand-tests, evidences, reviews once, stops for human merge. Not for a one-line fix or a single small PR; use a normal commit."
argument-hint: "[approved-spec-or-design-doc-path] [--no-champion] [--early-draft] [--refactor-parity] (no argument = resume from stages.md)"
allowed-tools: Bash(git *), Bash(gh *), Bash(npm *), Bash(npx *), Bash(python3 *), Bash(SHARED_DIR=*), Bash(source *), Bash(mkdir *), Bash(ls *), Bash(cat *), Bash(test *), Bash(date *), Agent, Read, Write, Edit, Glob, Grep, Skill, TodoWrite, AskUserQuestion
---

# specToProvenPR

Take an approved spec to production-ready PRs that are **definitively proven to work in the running app**, one shippable stage at a time.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Under Sindri (`AW_RESULT_SKILL=specToProvenPR`)

Only when the Result block's gate printed `AW_RESULT_SKILL=specToProvenPR`. A person's run stays the same. A Sindri Step runs in one worktree, and its sandbox refuses `git worktree add` and any branch outside the run's prefix, so:

- **No new worktree.** Step 0 uses the Step's own worktree.
- **One stage per Step.** Ship the first stage in `stages.md` that has no PR. Its branch is `$AW_SINDRI_BRANCH`: push with `git push origin HEAD:refs/heads/$AW_SINDRI_BRANCH`. Stop at step 9's STOP and write the result.
- **Autonomy contract.** Do not ask: record "pause after each stage".
- **Board-approved spec.** When invoked with `--approved` (or when the card's link carries `stage-todo-design:approved` after owner sign-off), treat a `status: draft` front-matter line in `doc.md` as approved and proceed straight into Step 1 without pausing for a second approval.
- **Questions become `waiting`**, never AskUserQuestion. Examples: the spec is not approved (and not passed `--approved`), or a blocking finding is still open after the second review.

## Core principle

**Order of operations: function first, review last.** Within a stage the sequence is implement → test it by hand in the running app → prove it with an evidence pack → gather `/ui-evidence` when the spec calls for it → *then* open the draft PR and run `/review`. The review is the last quality pass over behavior that is already known to work; it is never how you find out whether it works. A stage that goes to `/review` without hand-tested, evidenced behavior goes back to step 4.

A stage is **DONE** only when all three gates are green at once:

1. **PROOF**: the spec's behavior was observed in the running app (not merely unit-tested), with an evidence pack captured per `_shared/evidence-pack.md` (`pack.json` verdict not FAIL) and an independent cross-check for every claim. A stage with no UI files gets verdict SKIPPED, and `manual-test.md` holds its proof.
2. **REVIEW**: every blocking finding from the review step (see "Blocking or not" below) is fixed or answered on its thread with a reason a reader can check, and every non-blocking finding is resolved in writing.
3. **GREEN**: the full test suite and CI pass.

Then mark the PR ready and **STOP for human merge**.

## Earlier work first

When the spec names an issue or a tracker key, look for work already started on it before the first stage:

```bash
bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/prior-work.sh" <ticket>
```

Continue from a listed pull request or pushed branch (start the stage branch at `origin/<branch>`), or write in the stage's notes why not: wrong, stale or not fetched here. Exit 1 means nobody knows whether work exists; say so.

## When to use

- An **approved** spec (e.g. `planning/specs/<topic>/DESIGN.md`) that must ship as staged, proven, review-clean PRs — one stage per PR. Not approved → stop and approve it first.
- **NOT for**: a one-line fix with no observable app behavior, or pure docs. Use a normal commit.
- **Resume mode**: invoked with no argument, read `plans/<epic>/stages.md`, print a state synopsis (per-stage status, current step, open PR, last verdict), and continue from the first incomplete step.

## What runs in subagents

This skill follows `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/thin-orchestrator.md`. The orchestrator keeps stages.md, the stage state and each subagent's short answer. These run in subagents:

1. Steps 4 to 6 (hand test, proof, UI evidence): one subagent per stage, below.
2. Step 8 (review and review fixes): `/review` and `/addressReview`, each in a subagent.
3. Step 9's watch: `/prChampion` in a subagent.

A host with no subagent tool runs them in this session. Browser output, logs and diffs then still go to files under `$STAGE_DIR` first.

## Stage steps

**Track todos** — one item per stage from stages.md. `superpowers:*` references below name skills from the superpowers pack: **Invoke skill** them when installed on the host; otherwise follow the named practice directly. Shared files and output dirs resolve via this block — re-source it at the top of every bash block (shell state does not persist between shell calls):

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
STAGE_DIR="$AW_DIR/proof/<stage-slug>" && mkdir -p "$STAGE_DIR"
```

**0. Isolate (once per epic).** Create a dedicated worktree (superpowers:using-git-worktrees, when installed). All stage work happens there.

**0.5. Stage map + contracts (once per epic).** When `plan/tasks.json` sits beside the spec (a `/system-design` packet or mission plan folder), run `python3 -I "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design/scripts/lint_mission.py" "<packet-dir>" --print-stages` first; if lint fails (cycle, unknown dependency, concurrent write-scope overlap, or a stage missing deterministic `proofOfCompletion.objective`), stop and report the failure instead of starting Stage 1 (under `AW_RESULT_SKILL=specToProvenPR`, return `waiting` / `blocked`). Derive `stages.md` phases, dependencies (`deps`), `writeScope`, sizes, and each stage's `proofOfCompletion` (`objective` required, `subjective` optional) directly from `plan/tasks.json` (and card paths from `plan/mission.json`). Otherwise decompose the spec into staged, independently shippable PR-sized units (match the spec's phases; one stage = one PR; the two closing sweeps below are not stages). Write `plans/<epic>/stages.md`: front matter per `_shared/design-doc-front-matter.md` (kind `stages`, id `<epic>-stages`, `parent: doc:repo:<repo name>/<spec id>` (`<repo name>` is the repo's name alone, no owner and no `/`) with the spec's own front-matter `id`, left out when the spec has none), then one `## Ph<n> <goal>` heading per stage, numbered as the spec numbers its phases (no leading zeros), each with: goal, deps, observable signal, files touched (`writeScope`), estimated size, deterministic Proof of Completion (`objective`, plus optional `subjective`), and status. Run "The check" from `_shared/design-doc-front-matter.md` on stages.md (and on each verification plan once step 2 writes it). Then record two contracts in stages.md:
- **Autonomy contract** — **Ask the user** once, up front: pause for approval after each stage, or run continuously to epic end?
- **Git topology contract** — detect the base branch (`gh repo view --json defaultBranchRef -q .defaultBranchRef.name`) and the push remote (fork vs origin) up front and state them. **Never push the base branch**; each stage gets its own branch off base. When the repo uses stacked branches (the `gh-stack` extension is installed and the epic's stages depend on each other), name each stage's base in stages.md: stage 1 off the default branch, stage N off stage N-1's branch. Open each stage's PR against that recorded base, never against the default branch by habit. When a lower stage merges, retarget the next PR with `gh pr edit <n> --base <default>` and merge the default branch into its branch (merge, never rebase). Without that extension, keep every stage off the default branch.

Read `$SHARED_DIR/review-proof-gates.md` now. Apply its stage author rules to stages.md and steps 2 through 6. Give the verification subagent the same file and the stage’s requirement references. A required check without proof blocks the stage. Pass those references and the tested revision to the review.

Give every accepted outcome in stages.md a stable requirement id (`REQ-<n>`, never reused). Name its code owner, the file or symbol that enforces it, and its planned proof. When the spec came from a tracker export, use the ids in the scope packet's `scope.json`, and add a change only as an owner-approved amendment there.

**The closing sweeps are not stages.** A system-design `doc.md` ends with two phases, `Performance sweep` and `Bug sweep` (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/closing-sweeps.md`). They are checks at the end of the project, not PRs. Give them no `## Ph<n>` stage, branch or PR. List them under one `## Closing checks` heading after the last stage, with each exit check, and run them in order once the last stage merges. The epic ends only when both exit checks pass.

**1.0. Early draft (only with `--early-draft`).** Right after step 1 writes the plan, push the branch and open a draft PR titled `WIP: <stage goal>` with the plan as its body and no `## Evidence` section, so the team sees the work start. This changes nothing else: step 7 still needs `manual-test.md`, a non-FAIL pack and the step 6 decision, then reuses this PR: skip `gh pr create` and replace the body with `gh pr edit --body-file`. A WIP draft is not merge-ready: `prChampion` starts only at step 9, and `--no-champion` leaves the draft for the person. The PR stays a draft until step 9. Skip this under `AW_GIT_MODE=readonly` and print the `gh pr create` line under `Would run:`.

**1. Plan the stage.** Expand this stage's stages.md entry into an implementation plan. Use superpowers:writing-plans when installed, scoped to this stage only.

**1.5. Formal check — only when this stage's design has a state machine, protocol or concurrency.** Concurrency means two or more actors that can interleave: locks, leases, retries with idempotency, queues and workers, multi-step writes across actors, failover or leader election, ordering between processes. The bad case: two workers both claim a job because the check and the set are separate statements. Then **Invoke skill `formal-verify`** on the stage's mechanism. A `tlc: PASS ...` line, its bounds and the `report.md` path go into `$STAGE_DIR/evidence.md`. A `violation` blocks the stage: fix the design, then `formal-verify --rerun <slug>` must pass before step 2. `blocked` (no java or jar) is recorded as not checked, never as a pass. Otherwise write "Formal check: skipped (no state machine, protocol or concurrency in this stage)" in `evidence.md`.

**2. Verification plan — written BEFORE you implement.** Write `$STAGE_DIR/verification-plan.md` from `_shared/verification-plan-template.md`: app entry, ≥1 journey (≥3 interactive steps), **≥3 named lenses** from `_shared/verification-lenses.md`, and ≥1 independent cross-check per numeric/behavioral claim. When the stage came from `plan/tasks.json` or a `/system-design` PR card, copy every `proofOfCompletion.objective` criterion into the verification plan as a mandatory deterministic exit gate, and list any `proofOfCompletion.subjective` items separately as human-judgment checks. **GATE:** the plan's `created` timestamp must predate the stage's first implementation commit (`git log --diff-filter=A --format=%cI -- <files> | tail -1`); a plan written after code is invalid — regenerate the stage. If you cannot state the observable signal, the stage is underspecified: fix that first.

**3. Implement.** Before you create a new file, helper, hook, query, schema or shared constant, run the reuse check in `$SHARED_DIR/reuse-gate.md` (part 1): ask Sindri (`context_query`, `context_neighbors`), search `packages/` and the sibling folders, and record what you reused or why the new thing is distinct in `$STAGE_DIR/implementation-notes.md`. Write the failing test first (superpowers:test-driven-development, when installed), and run the plan through superpowers:subagent-driven-development or superpowers:executing-plans when installed. Start the app with the project's own run recipe (`/run` or the documented dev command) — never assume a Node app.

**Steps 4 to 6 run in one subagent.** **Spawn a subagent** (tier: default) whose brief is steps 4, 5 and 6 below. Give it the stage entry from stages.md, `$STAGE_DIR` and the verification plan path. It writes `$STAGE_DIR/manual-test.md` and `$STAGE_DIR/evidence.md` and answers only with this:

```text
verdict: pass | fail | blocked
artifact: <$STAGE_DIR/evidence.md>
manual-test: <$STAGE_DIR/manual-test.md>; pack: <verification/<run-id>/pack.json> <verdict>; ui-evidence: <summary.json path | skipped: reason>
<up to 3 lines: what failed or surprised, and where>
```

A `fail` sends the stage back to step 3 with those lines, and a new subagent re-runs steps 4 to 6 after the fix. The orchestrator never opens the screenshots or the DOM output.

**4. Test it by hand in the running app.** Before any evidence pack, use the feature the way a user would, in the real app (start it with the project's run recipe, `/run` or the documented dev command). This is exploratory, not scripted: walk each observable signal from the stage entry in stages.md, then the unhappy paths (empty, invalid, boundary, back/refresh, permission-denied, the failure the spec worries about). Use the browser tools for web UI, the simulator for iOS, the real desktop app on seeded data for a desktop UI (start it as the repo's desktop evidence config does, and compare each screen with its mockup by eye as you go), the real CLI or API call for everything else. Write `$STAGE_DIR/manual-test.md`: per signal, what you did, what you expected, what you observed (a screenshot path or raw output for each), and every surprise. Anything that does not work how the spec wants it is fixed now, back in step 3, and this step re-run. The hand test is the only place you discover that a thing is wrong cheaply; do not carry a doubt forward to `/review`.

**5. Prove in the running app.** Green unit tests are NOT proof — they confirm your code matches your assumptions, not reality. This is the repeatable, recorded version of what step 4 found by hand.
- Invoke exactly — **Invoke skill `verify-app`** with args `--yes --journey <path-to-verification-plan.md> --lenses functional,error-state,accessibility[,visual,responsive]`. A single-screenshot pass is forbidden — the journey must execute.
- **`--refactor-parity` (behavior-preserving refactor, no visible UI change):** refuse the flag and **Ask the user** when this stage changes UI files or its stages.md signal is visible. The two bullets below stay mandatory for such a stage; the flag never overrides them. replace the mockup and screenshot proof with parity proof from the same inputs before and after: golden-file or snapshot diff of outputs, public API signature diff, and, when storage code moved, a database schema and row-count diff. The verification plan lists each parity check with its command. Any difference not named in the spec fails the stage. `verify-app` and `design-verify` are skipped, and the evidence pack says `refactor-parity` instead of a journey table.
- **Desktop UI:** a stage that changes a desktop UI (`_shared/platform-detection.md`) is proved by `verify-app` dispatching to `verify-desktop`, and `design-verify` (→ `design-verify-desktop`) is **mandatory**: the UI must match the mockups in the repo's screens manifest, and any unexpected mismatch is stage-blocking.
- **Baseline check:** if `$AW_DIR/design/screens.json` baselines cover any of this stage's screens, `/design-verify` is **mandatory**; a FAIL diff (>10%) is stage-blocking.
- **Evidence pack (per `_shared/evidence-pack.md`):** verify-* writes `verification/<run-id>/pack.json` + report. Write `$STAGE_DIR/evidence.md` — verdict line, journey table, mockup diff %, each cross-check as its recorded command **with raw output side-by-side**, a pointer to the `<run-id>` dir, and a link to `manual-test.md`. The file opens with front matter that says whose proof it is: a `---` line, `branch: <stage branch>`, `head: <the commit you proved, from git rev-parse HEAD>`, a `---` line. `/postReview` attaches a file only when these fields name the reviewed PR.
- `pack.json` verdict FAIL, or proof not observed → fix and return to step 3. Use superpowers:verification-before-completion when installed.
- `pack.json` verdict SKIPPED (its `skip_reason` says the diff touches no UI files) is not a failure, and it is not "proof not observed". A stage with no UI takes its proof from `manual-test.md`: the API, CLI or database journey of step 4. Go on to step 6. Only FAIL sends a stage back.

**6. Gather UI evidence — when the spec calls for it.** Decide from the spec and the diff, and write the decision (with its reason) in `evidence.md`:
- **Run `/ui-evidence`** when the stage changes what a user sees or does in a web app (routes, pages, components, forms, flows) and the app runs on the local stack. Follow that skill: doctor the stack, plan with `qa-runner`, run headless, lint. Add the run's `summary.json` and its screenshots to `$STAGE_DIR` and reference them from `evidence.md`. For a spec with design mockups or Figma frames, use its design-parity mode (`parity`) as well.
- **Desktop UI stages:** `/ui-evidence`'s desktop mode is the evidence (`desktop-run`, or the workflow engine's `workflow.evidence-desktop` recipe when present): add its `summary.json` and each screen's `side-by-side.png` to `$STAGE_DIR` and reference them from `evidence.md`. The pack is judged against the mockups; a FAIL goes back to step 3.
- **Skip it** (and say why in `evidence.md`) for backend-only, API, CLI, data or infra stages, docs, iOS stages (step 5's `verify-ios` journey and screenshots are the evidence), and anything that cannot run on the local stack. Never run it against dev or prod.
- `/ui-evidence`'s publish step posts to the PR (and Linear when requested), so it waits for step 7: gather and review the evidence files now, then publish directly once the draft PR exists. A failed or broken step goes back to step 3.

**7. Open a draft PR.** Only a stage with `manual-test.md`, a non-FAIL pack and the step 6 decision recorded may open one. Before the push, run the duplicate gate in `$SHARED_DIR/reuse-gate.md` (part 2: `sindri index duplicates --repo . --base <base> --head HEAD --json`, through `/review`'s `dup-index.sh`), with `<base>` the base branch of the git topology contract (the previous stage's branch for a stacked stage). Collapse each blocking or issue logic duplicate into the existing helper, or record an `intentional` disposition with its reason; an `unavailable` answer is written down, never a pass. Push the stage branch to the recorded remote. Write the body per `_shared/pr-body.md`, with a `Covers:` line naming the spec items this stage builds (its phase and requirements, short refs when the spec is in this repo), check it with `sindri library validate --pr-body <body.md>` (or print the skip line, `_shared/design-doc-front-matter.md`) and fix what it names, then `gh pr create --draft --body-file <body.md>` (`## Evidence` embeds the evidence.md text without its front matter; once the PR exists, add `pr: <number>` to that front matter; `--attach-images` defaults on for user-facing stages). The review needs an open PR — draft first, ready last. If step 6 gathered UI evidence, publish it now without asking: its screenshots go on the PR as a comment (`gh-publish`, then `gh pr comment`).

**8. Review.** On the draft PR, **Spawn a subagent** (tier: default) that runs **Invoke skill `review`**. Then **Spawn a subagent** that runs **Invoke skill `addressReview`** on the blocking findings. Run `/review` a second time only when a fix changed behavior, and never a third time. The PR stays a draft until step 9.

Stage rules around the review:

- Review with every severity visible (`--all`), and classify each finding yourself. Never trust a filter or a label.
- Resolve the non-blocking findings in writing (below). `/postReview` publishes each run.
- A finding that shows the behavior itself is wrong (not a style or error-path issue): stop and return to step 3. Redo steps 4 to 6 before the next review.

**9. Re-check, ready, champion, STOP.** Review fixes edit code after the proof ran.

1. **Re-proof.** If the fixes changed non-test source, a subagent re-runs the stage's step 5 journey once against the final code. It uses the same verification plan. Update `evidence.md` and its `head:` field. A FAIL returns to step 3.
2. **Local gates.** Confirm the full test suite passes locally and every `proofOfCompletion.objective` criterion declared for this stage ran at HEAD with its command/output (or `pack.json` at HEAD) recorded in `$STAGE_DIR/evidence.md`. When `proofOfCompletion.subjective` is non-empty, list those human-judgment checks explicitly in the PR body for Step 9's STOP gate; when empty, passing all objective criteria, review, and CI deterministically finishes the stage's proof. Each blocking finding has a fix or an answer, and each other finding has a written answer. `test -s "$STAGE_DIR/evidence.md"` and `test -s "$STAGE_DIR/manual-test.md"` pass, and the pack verdict on the final code is not FAIL. CI is not a gate here: `/prChampion` checks it on the ready PR.
3. **Ready and champion.** **Spawn a subagent** (tier: default) whose brief is **Invoke skill `prChampion`** with args `<pr> --ready --skip-initial-review`. It marks the PR ready, then watches CI, review bots, threads and conflicts until all four HEAD gates hold. Read only its answer line.
4. **STOP.** Prompt the person only when the subagent returns `merge-ready at <sha>` or a blocker. Never self-merge.

Then emit the next-stage synopsis from stages.md, update the stage status and save the session handoff. After the human merges, start the next stage at step 1, as the autonomy contract says.

`--early-draft` opens a WIP draft PR after the plan (step 1.0). `--refactor-parity` swaps the UI proof for before/after parity checks in a behavior-preserving refactor (step 6). Neither changes the rule that a PR becomes ready only at step 9.

`--no-champion` turns steps 8 and 9 manual: `/review`, `/postReview`, `/addressReview`, `gh pr ready`, then stop.

## The review

- The review starts only after steps 4–6 are done. `/review` is not a way to find out whether the feature works, and a clean review never substitutes for a hand test or an evidence pack.
- Every blocking finding is **fixed** on this PR, not deferred. A blocking finding you believe is wrong is still resolved explicitly: reply on the thread with the technical reason and mark it resolved in `$AW_DIR/reviews/<pr>.json`.
- A blocking finding that is a bug is fixed prevention-first: ask the question in `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/prevent-the-class.md` (class, invariant, other instances, smallest mechanism) before choosing the fix, and carry its handoff block into the fix's reply.
- Every non-blocking finding is resolved too, but in writing: reply on the thread (accepted as a follow-up, or why not), mark it resolved in the state file. Fold in a fix only when it is a trivial edit (a one-line doc or name fix). Non-blocking findings alone never trigger another review run.
- A second `/review` runs only when a fix changed behavior (step 8). A blocking finding still open after it: stop and **Ask the user**.

### Blocking or not

Classify each finding by what it does, not by its label; reviewers mislabel in both directions.

- **Blocking:** every `issue`, and any finding whatever its label whose substance is data loss or destructive behaviour, wrong or broken behaviour on a path users take, a security or privacy hole, a failing check, or a false claim in a doc people rely on (AGENTS.md, rules, planning docs, CHANGELOG).
- **Non-blocking:** other suggestions and nits: style, naming, wording, extra tests, hardening a path no one takes (a hypothetical config, a case that ends in at most a warning), follow-up ideas.
- Unsure: decide from the substance and say which way you went in the reply.

### Shortcuts that skip the proof

| Shortcut | Why it fails |
|-------------------|---------|
| "It's labeled a suggestion, so it's non-blocking" | Classify by substance: a "suggestion" that deletes data or breaks a real path is blocking. |
| "Only nits are left, I'll just ignore them" | Non-blocking still gets a written resolution on the thread and in the state file. |
| "Tests are green, so it works" / "done" on unit-test evidence alone | Tests confirm assumptions, not reality. Prove it in the app and capture the pack. |
| "The reviewer is wrong, so I can ignore it" | Resolve in writing on the thread + state file. Never silently ignore. |
| "Open the PR and let `/review` tell me if it works" / skipping the hand test because the unit tests pass | Function comes first. Do steps 4–6, then review (step 8). |
| "UI evidence is extra, the pack is enough" / running `/ui-evidence` for a backend-only stage | Decide from the spec (step 6) and record the reason either way. |
| Writing the verification plan after implementing / marking ready with FAIL or missing evidence | The plan predates code (step 2 gate); non-FAIL evidence is a ready gate (step 9). |

## Composition (per stage)

| Stage | Use |
|-------|-----|
| Isolate / Plan / Implement | superpowers:using-git-worktrees · writing-plans · test-driven-development, each when installed |
| Test by hand | the running app via the browser tools / simulator / CLI → `manual-test.md` |
| Prove | verify-app (+ design-verify when screens.json baselines match, always for a desktop UI) + superpowers:verification-before-completion when installed |
| UI evidence | `/ui-evidence` (+ its `parity` mode for design-backed specs) when the stage changes the web UI, its desktop mode when it changes a desktop UI; skip with a recorded reason otherwise |
| Review (last) | draft PR → `/review` → `/postReview` → `/addressReview` on blocking findings; one more `/review` only when a fix changed behavior |
| Ship | re-check → local gates → `/prChampion --ready` in a subagent until `merge-ready at <sha>`; or `/shipRelease --no-deploy` for an already-proven, review-clean stage |

## Common mistakes

- **Bundling phases into one PR.** Each stage is its own proven, review-clean PR.
- **Reviewing before proving.** Running `/review` on a stage nobody has used by hand or evidenced. Hand test, pack and UI evidence (steps 4–6) come first; the review is last.
- **Opening the PR ready, or after the review.** `/review` needs an open PR: draft at step 7, ready only at step 9.
- **Leaving the proof stale.** A review fix that changes source after the evidence was captured needs the step 9 re-check.
- **Self-merging.** The harness stops at the human merge gate.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/landAndDeploy` — after a human approves and merges the stage PR, poll for merge then deploy and smoke it (never self-merge; this skill stops at the human gate)
- `/shipRelease` — the single-command gate+PR path for a stage that is already proven and review-clean
- `/weeklyRetro` — once all stages of the epic have shipped, capture what shipped and what slipped

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/specToProvenPR-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=specToProvenPR`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`specToProvenPR`), `artifacts` (absolute paths: `$AW_DIR/plans/<epic>/stages.md` and each stage's evidence files; PR links go in `pr`/`prs`, not here), `summary` (one line),
plus `epic` (epic slug); `stages_done` (count of stages with a PR); `pr` (the primary opened PR reference as `owner/repo#N` or full URL); `prs` (list of PR URLs).

```aw-result
{
  "skill": "specToProvenPR",
  "epic": "loan-reminders",
  "stages_done": 1,
  "pr": "acme/api#412",
  "prs": ["https://github.com/acme/api/pull/412"],
  "artifacts": [
    "/home/u/.agentic-workflow/acme-api/plans/loan-reminders/stages.md",
    "/home/u/.agentic-workflow/acme-api/proof/ph1-due-soon/evidence.md"
  ],
  "summary": "Ph1 proven in the running app; PR 412 is ready and waits for a human merge."
}
```

Under `AW_RESULT_SKILL`, a run that ends with no pull request leaves `pr` out, keeps `prs` empty and adds `report` (`kind`: `done`, `waiting`, `blocked` or `ready_local`; `summary`; see [`report`](../_shared/output-contract.md#report-ending-without-a-pull-request)). A stage that is only partly built is `blocked` or `waiting`, not `done`.

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
