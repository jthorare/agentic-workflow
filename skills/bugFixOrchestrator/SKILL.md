---
name: bugFixOrchestrator
description: Drive a bug ticket (Linear ID/URL or pasted text) to a proven resolution — investigate with /rootCause, have implementer subagents fix it, and call it resolved only when the same check that failed before the fix passes after it AND judge resolution-check agrees the reported problem is solved.
argument-hint: "<linear-issue-id-or-url | pasted ticket text> [--handoff <path>] [--no-champion]"
allowed-tools: Bash(git *), Bash(bugfix-state:*), Bash(ui-evidence:*), Bash(bash *), Bash(source *), Bash(locked *), Bash(command *), Bash(SHARED_DIR=*), Bash(TK=*), Bash(REPO=*), Bash(STATE=*), Bash(echo *), Bash(mkdir *), Bash(cat *), Agent, Read, Write, Glob, Grep, Skill, AskUserQuestion, mcp__claude_ai_Linear__get_issue, mcp__claude_ai_Linear__save_comment
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Bug Fix Orchestrator

You are the **orchestrator**. You never edit product code yourself: you dispatch, read evidence, and
decide. "Tests pass" is never enough — a ticket is resolved only when:

1. the **same** check that failed on the unfixed code passes on the fixed code, and
2. `judge resolution-check` returns `resolved` for the ticket's brief as reported.

A fix that passes the check but that the judge calls `partial` is not resolved, and it is not thrown away: it ends as
`partial` with a draft PR that says what is not proven (Phase 6).

Every phase change goes through the `bugfix-state` helper, which owns the state file and **refuses**
(exit 3, one stderr line starting `refused:`) any step the rules don't allow. Exit 2 is a usage error
(fix the command), 1 is bad input. On a refusal, report the reason to the user and follow it —
never work around the helper, edit `state.json`, or write or edit evidence files (`summary.json`,
test results) yourself. Evidence comes only from `bugfix-state run-ui` and `run-test`, and the judge
is asked only through `bugfix-state judge` — never run `judge resolution-check` yourself.

Design: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/docs/superpowers/specs/2026-09-29-bug-fix-orchestrator-design.md`.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Setup

Re-run this block at the top of every shell call (shell state does not persist):

```bash
command -v bugfix-state >/dev/null || { echo "run ./setup.sh from the agentic-workflow checkout"; exit 1; }
TK="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}"
SHARED_DIR="$TK/skills/_shared"
bash "$SHARED_DIR/require-scripts.sh" "$TK/skills/bugFixOrchestrator" scripts/locked.sh || exit 3
source "$SHARED_DIR/repo-slug.sh"   # sets REPO_SLUG
# locked.sh holds the QA-stack lock (one holder) and one slot of the box-wide heavy-job lock, waits while either is
# busy, and frees both however the command exits:
locked() { bash "$TK/skills/bugFixOrchestrator/scripts/locked.sh" "$@"; }
REPO="$(git rev-parse --show-toplevel)"
STATE="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bugfix/$REPO_SLUG/<ticket-slug>"   # <ticket-slug>: Linear id lowercased (eng-123) or a short kebab summary
mkdir -p "$STATE"
```

Call the helper as `bugfix-state <command> --state "$STATE" …`. `AW_STATE_DIR` must be the same one the judge
uses (set it or leave it unset for both).

**Resume first:** if `$STATE/state.json` exists, run `bugfix-state resume --state "$STATE"` and
continue from the `next` action it prints. Its answer overrides your memory of where you were. If the
phase is `fix` or `evaluate` and candidates are recorded, the main checkout may still be detached from
an interrupted evaluation: check `git -C "$REPO" status -sb`, and detach at the commit `next` names
(or `git -C "$REPO" checkout bugfix/<ticket-slug>`) before running anything.

**The frozen environment is gone.** A resumed session can have another `PATH` or `HOME`. Then `record-run` refuses the run
with AW-BUGFIX-014, naming the variables that differ, and `judge` refuses the phase. First set the old values again; if
they can't be restored (the directories are gone, the old shell is lost), recover instead. Never edit `state.json` and
never start over by hand:

1. Make a clean checkout of `baseline.commit` and one of the candidate's commit (`status` shows both), each the way Phase 4
   makes a worktree, with dependencies installed when the check needs them.
2. `locked bugfix-state recover --state "$STATE-recovered" --from "$STATE" --candidate <id> --baseline-cwd <red checkout> --cwd <candidate checkout>`
3. It runs the frozen command in both, under the current environment. Use `$STATE-recovered` as `STATE` from now on (copy
   `sweep.md` and `red-base` if they exist), and `judge <id>`. A refusal (AW-BUGFIX-026 or another) is final: report it.
   A test that passes in your shell is not a result.

Tell the person which variable names changed (the response's `changed`), never their values.

**One locked run at a time:** every test run, `ui-evidence` run, or dependency install goes through
`locked <command…>` — never two at once. `locked` holds the QA-stack lock (one holder) and a slot of the
box-wide heavy-job lock (at most two heavy jobs on the box, `AW_HEAVY_SLOTS`).

**A busy lock means queued, not passed or failed.** `locked` waits up to `AW_QA_WAIT_SECONDS` (5400), longer than
a shell tool call lasts: start it in the background and wait for it to finish. Its notes (`locked: still queued …`)
need no action. Never start a second copy (it exits 73), never delete or move a lock, and never point
`AW_QA_STACK_LOCK` or `AW_HEAVY_JOB_LOCK` somewhere else. A line that ends `the command did not run` reports no
verdict on the check. Exit 73 means this copy did not run because the same command is already queued. Exit 75 is
the wait deadline: stop and report the run as blocked on the lock. Exit 129, 130 or 143 is a cancel. Every other
exit status is the command's own.

**What needs the stack.** A run needs the QA stack when it installs dependencies. It also needs it when it starts
or talks to the app's servers, a browser, the shared database or cache, or their ports. So every `ui-evidence` run,
`run-ui` and integration or end-to-end test needs it. An isolated unit test (no server, browser, database or fixed port) does not. It
still goes through `locked`, which takes both locks: this rule records what a concurrency change could rely on
and changes nothing by itself.

**Keep logs out of this session.** This skill follows `$SHARED_DIR/thin-orchestrator.md`. From a test run or a `ui-evidence` run, read only the printed `evidence` path and the pass or fail line. Never paste the full output into the reply or into a brief. When a question needs more, read only the lines it needs (`rg -n`, `sed -n`). Phase 2's investigation and Phase 6's ship run in subagents (below).

**Refusals to expect:** a dirty tree or untracked files on `run-test`, `run-ui`, `record-candidate` and
`record-run`; a check command that is not a plain test runner or that changes the frozen environment
(`AW_BUGFIX_CHECK_ENV`, which is frozen at the baseline run: set it before that run, since a name added later is not compared); a busy state lock (retry after a moment; `AW_BUGFIX_LOCK_WAIT_SECONDS`); and
`DOTNET_SYSTEM_IO_DISABLEFILELOCKING` being set (unset it). A check run times out after 30 minutes
(`AW_BUGFIX_CHECK_TIMEOUT_SECONDS`); it is stopped with SIGTERM first (its EXIT trap runs), then killed after a 30 s grace
(`AW_BUGFIX_CHECK_GRACE_SECONDS`), and nothing it started is left running. Report the printed reason and follow it.

**Per-repo config (optional).** Several steps below read `<repo>/.agentic-workflow/repo.json` through `bash "$SHARED_DIR/repo-config.sh" get repo <key> --json` (keys: `variants`, `siblingSurfaces`, `dataRepair`, `environments`, `tickets`). Every such step reads the same way: run the reader; when it is missing, or it exits 3 (no file) or 4 (no key), skip the step and keep the behaviour this skill had without it. Exit 5 (schema-invalid): skip that step and say so in `resolution.md`; never stop the fix because of it. Exit 2 (usage): fix the call.

**Dispatch briefs:** the brief-scope gate reads each subagent prompt. Every dispatch below must
contain explicit `Goal:`, `Acceptance criteria:` and `Proof command:` lines.

## Phase 1 — Intake

1. Linear ID or URL → `mcp: linear/get_issue`. Otherwise use the pasted text. `--handoff <path>` is not part of the ticket.
2. Write `$STATE/ticket.json`:
   ```json
   { "source": "linear|text|github", "id": "ENG-123, #123 for a GitHub issue, or null", "title": "...",
     "brief": "<title + full description, VERBATIM — do not summarise or edit>",
     "expected": "<the expected behaviour>", "actual": "<the observed behaviour>" }
   ```
   If the ticket has no clear expected behaviour, **Ask the user** once for it — that sentence is the
   acceptance target for everything after it.
3. `bugfix-state init --state "$STATE" --ticket "$STATE/ticket.json"`
4. When the ticket has an id, look for work already started on it:

   ```bash
   bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/prior-work.sh" <ticket>
   ```

   For each pull request or branch it lists, read the diff and the ticket's handover comments. Continue from it:
   start the working branch at its head (`origin/<branch>`) and keep its failing test if it fails for the ticket's
   symptom. Don't continue when it is wrong, stale or not fetched here; write which and why in `resolution.md`, so
   two branches never carry the same fix unexplained. Exit 1 means nobody knows whether work exists; say so there.

## Phase 2 — Investigate

1. **A handoff can come with the ticket.** `--handoff <path>` names a handoff that `rootCause` wrote before this run. The value can arrive as `(the text in <file>)`. That file holds a JSON string, and the path can sit inside an `<untrusted>` tag (`&amp;` stands for `&`). Use only the path. When you can read the handoff and its `status:` line is `diagnosed`, don't run `rootCause` again. Take that path as `handoff_path` and go to step 2. Steps 3-7 apply to it as to any handoff. This holds on a resume too: when `resume` says to run `/rootCause`, use this handoff first.
   When a handoff was given and you don't use it, put its path and the reason in `resolution.md` and in your reply, in one line.
   In every other case (no flag, an empty value, a file you can't read, another status), do as follows. **Spawn a subagent** (tier: default) whose brief is **Invoke skill `rootCause`** with args `--investigate-only --depth 1 "<symptom from the brief>"`. The brief asks for this answer only: rootCause's `handoff_path`, its `status`, and a summary of at most 3 lines. Stack traces, logs and `git blame` output stay in the subagent. A host with no subagent tool runs rootCause in this session.
2. Take `handoff_path` from the subagent's answer, then
   `bugfix-state advance investigate --state "$STATE" --evidence <handoff_path>`.
   `handoff_path` is `null` (rootCause stopped before it wrote a handoff) → stop as unresolved with
   rootCause's `summary`; never guess a path.
3. Refused because the handoff status is not `diagnosed` (rootCause returned `unfixed`), because no
   hypothesis is confirmed and fewer than two are open, or because it has no Root Cause → re-run
   `/rootCause` with more context (once more; then stop as unresolved). A handoff with no confirmed
   hypothesis but two or more open ones is accepted: the first attempt is then mode B, never a single
   implementer on an unconfirmed cause. From here on the helper uses its own
   snapshot of the hypotheses and root cause; editing the handoff changes nothing.
4. **The handoff must carry the handoff block** from `$SHARED_DIR/prevent-the-class.md` (Failure class, Invariant,
   Affected scope, Prevention decision, Mitigation, Proof). If the diagnosed handoff lacks it, send `/rootCause` back
   once for it (its Phase 3.6); do not go on to Phase 3 without it. This changes nothing about the helper's
   checks: it is your own gate.

5. **Classification gate (stop and close).** Read the handoff's `## Classification` section (written by `/rootCause`). Two lines matter:
   - Baseline: `matches baseline` | `differs (intended)` | `differs (bug)`.
   - Origin: `regression (introduced by <PR>)` | `as designed` | `long-standing bug`.

   When Baseline is `matches baseline` or `differs (intended)`, or Origin is `as designed`, **stop before Phase 3**: no branch, no regression test, no implementer. Draft the reply for the ticket (what the screen does, which variant, why that is the intended behaviour, with the handoff's evidence) and **Ask the user** whether to post it and close the ticket (`mcp: linear/save_comment`; closing follows `tickets` in repo.json when set). Then `bugfix-state advance report --state "$STATE" --unresolved`, and report the status as `unresolved` with the summary "closed as designed" or "waiting for the owner's answer". A handoff with no Classification section: carry on as before and say so in `resolution.md`. `differs (bug)` with any Origin continues to Phase 3.
6. **Explain it in product words.** Before Phase 3, tell the person (and later put in the report) the bug and the planned fix as: which screen, which variant, who sees what, before -> after. One short paragraph, no file names. When the mechanism has more than two steps, add a diagram (tldraw per the user's global rules; Mermaid when it isn't running). Pick the format with `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md`; a flowchart is never the default.
7. **Start the sweep.** The handoff's Affected scope and Sweep sections are the starting list; Phase 4 and 5 finish it (see `$SHARED_DIR/prevent-the-class.md`, "Sweep for the other instances").

**Race or ordering bug.** Concurrency means two or more actors that can interleave: locks, leases, retries with idempotency, queues and workers, multi-step writes across actors, failover or leader election, ordering between processes. If rootCause's handoff came from a `formal-verify` counterexample whose steps reproduce the report, accept that trace as root-cause proof and keep its `report.md` path with the handoff evidence. It adds to Phase 3, never replaces it: the failing check below is still required before any fix, and the before/after run of that check stays the proof of resolution. Put the `report.md` path (and the `--rerun` result after the fix) in `resolution.md`. Otherwise `resolution.md` says in one line: "Formal check: skipped (not a race, ordering or state-machine bug)".

## Phase 3 — Reproduce (the check must FAIL first)

**Preflight:** `git -C "$REPO" status --porcelain` must be empty — every helper step refuses a dirty
tree, and committing the user's unrelated work into the baseline would pollute every diff the judge
sees. If it isn't empty, **Ask the user** to commit or stash first. Confirm the current branch is the
base they want the fix built on.

Create the working branch — **never commit to the base branch**: `git checkout -b bugfix/<ticket-slug>`.
The check is committed here; that commit is the **baseline**, and every candidate starts from it.

**Stacked on another PR?** When the base branch is another PR's branch, not main, keep the commit you cut from, before the check is
committed: `git -C "$REPO" rev-parse HEAD > "$STATE/red-base"`. Phase 3 passes it on below; without it the judge sees that PR's whole
diff as part of the red. If you merge the other PR's branch again before the baseline, write the file again with the commit you merged.

**UI bug** (rootCause's repro steps are navigate/click/fill against the web app):

1. `command -v ui-evidence >/dev/null || { echo "run ./setup.sh from the agentic-workflow checkout"; exit 1; }`, then `ui-evidence doctor`, run as the **stack preflight** below says. Do nothing else in this phase until it passes.
2. **Spawn a subagent** of type `qa-runner`. It is read-only and returns a script plan as JSON; there
   is no PR diff, so give it rootCause's repro steps and the route map instead. Every step's
   `expectedState` must come from the ticket's **expected** behaviour, not the current behaviour.
3. Write the returned JSON to `$REPO/.ui-evidence/<ticket-slug>.json` and commit it.
4. Run it on the unfixed code through the helper, which runs ui-evidence itself (with
   `--app-build` set to `HEAD`) and registers the summary:
   `locked bugfix-state run-ui --state "$STATE" --check .ui-evidence/<ticket-slug>.json --cwd "$REPO"`
   Evidence = the printed `evidence` path.

**Stack preflight** (web only). A person's run uses `ui-evidence doctor` as it is: it takes this checkout's slot when it has a slot file, else the main stack. Under Sindri the run also names its checkout, so it never drives another checkout's app. Run every `ui-evidence` call, and every `run-ui`, from `$REPO` with:

```bash
if [ "${AW_RESULT_SKILL:-}" = bugFixOrchestrator ]; then export UI_EVIDENCE_WORKTREE="$(git -C "$REPO" rev-parse --show-toplevel)"; fi
# The repo's own untracked config stays in the main checkout; a worktree does not get a copy.
MAIN="$(dirname "$(git -C "$REPO" rev-parse --path-format=absolute --git-common-dir)")"
CONFIG="$MAIN/.agentic-workflow/ui-evidence/.ui-evidence.local.env"
if [ -z "${UI_EVIDENCE_CONFIG:-}" ] && [ ! -f "$REPO/.agentic-workflow/ui-evidence/.ui-evidence.local.env" ] && [ -f "$CONFIG" ]; then export UI_EVIDENCE_CONFIG="$CONFIG"; fi
ui-evidence doctor
```

Never print that file or copy a value out of it.

Each of these is a **missing prerequisite, not a product result**: an unhealthy stack or a run refused with `preflight blocked`. Then:

- Record no run and start no attempt. Do not `advance report --unresolved`. Never try another port or a hosted environment.
- Stop and give the person the failure lines as printed.
- Say what to do about them: set the named setting, claim a stack slot in this checkout, or start this checkout's app.
- Name the resume point: the current phase, continued by running this skill again with the same ticket (**Resume first**).

On resume, keep the diagnosis, branch and check already made. Run the preflight again before the next run.

**Desktop UI bug** (the repro steps drive a desktop app, per `_shared/platform-detection.md`): the check is the desktop evidence run on the screen that shows the bug, judged against its mockup. Read `$TK/skills/_shared/desktop-evidence.md` for the config; name the affected screen(s) from the repo's screens manifest, which is the check file. Run it on the unfixed code through the helper like a test (`run-test`, the manifest as `--check`, and `ui-evidence desktop-run <manifest> <run-dir> --screens <names>` as the command; use that **exact** command, run directory included, for every later run; `desktop-run` reuses the directory). The result `run-test` registers is the evidence; copy `<run-dir>/summary.json` and each screen's `side-by-side.png` out after every run, since the next run overwrites them. Only a baseline exit of 2 (a screen failed) reproduces the bug: an exit of 1 or 4 (refused, or the app or driver failed) is a broken run, so fix it and run again. If the helper refuses the command, stop and tell the user: never run it outside the helper or write the evidence yourself. A bug the mockups do not show (state, not looks) is a regression test under **Anything else** instead.

**Anything else:**

1. **Spawn a subagent** of type `lean-coder` to write **only** a regression test for the expected
   behaviour (no fix) and commit it on `bugfix/<ticket-slug>`. If the repo has a dedicated test
   directory (`tests/`, `__tests__/`, `spec/`), put the test there: the helper protects the check's
   whole directory, so a test colocated with product code would make every fix in that directory
   need the user's approval. (`Goal:` a failing regression test
   for <expected behaviour>; `Acceptance criteria:` fails on the current code for the reported reason,
   committed, no product code changed; `Proof command:` the test command for that file.)
2. Run it through the helper, which executes the command itself and registers the result:
   `locked bugfix-state run-test --state "$STATE" --check <test-file> --cwd "$REPO" -- <test runner command with the test file as its own argument>`
   Evidence = the printed `evidence` path. Use this **exact** command for every later run of the check.
   The helper refuses inline-code wrappers (`sh -c`, `node -e`, …) and non-runners (`grep`, `cat`, …):
   the command must execute the test.

Then: `bugfix-state advance reproduce --state "$STATE" --evidence <evidence> --check <script-or-test-file> --cwd "$REPO"`
When the branch is stacked on another PR, add `--red-base "$(cat "$STATE/red-base")"`. It can't be added later.

- Refused because the check **passed** → the bug is not reproduced. **Ask the user**: refine the
  check, or stop. A check that already passes can never prove a fix.
- Refused because steps are **broken** (selector problem, no failed step) → have `qa-runner` repair
  the script once, commit, and re-run; if still broken, **Ask the user**.
- Refused with AW-BUGFIX-025 → the red base is not a commit below the baseline. The message names the commit to pass when the other
  PR's branch moved on; check that it is the commit you cut from, then run the command again with it.

From here on the check is **frozen**: the helper refuses any later run whose check file, executed
script, or test command differs from the baseline. Implementers must never edit it.

## Phase 4 — Fix

Choose the mode, then `bugfix-state start-attempt --state "$STATE" --mode <A|B|C>`:

| Mode | When | Dispatch |
|------|------|----------|
| **B** competing | A previous attempt failed (or no hypothesis is confirmed: then it is the first attempt) **and** the handoff has ≥ 2 hypotheses not ruled out (the helper enforces both) | 2 implementers, each on a **different** open hypothesis, each in its own worktree — **Dispatch in parallel**. Re-dispatch the hypothesis whose fix just failed only if the failure reasons point at the implementation, not the hypothesis |
| **C** split | The confirmed hypothesis's cause-site files span more than one area (e.g. an API route and a UI component) | One implementer per area, **in sequence** on one worktree, each given the previous one's diff |
| **A** single | Otherwise | One implementer in one worktree |

Create each worktree from the **baseline commit** (`bugfix-state status --state "$STATE"` shows
`baseline.commit`), never from a failed attempt:

The branch is `bugfix/<ticket-slug>-a<attempt>` in modes A and C, and `bugfix/<ticket-slug>-a<attempt>-h<hypothesis#>` in mode B. Ask Sindri for the tree first, in a Bash call of its own:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
"$SHARED_DIR/sindri-worktree.sh" create <branch> <baseline-commit>; echo "exit $?"
```

- `exit 0`: the printed path is the worktree. A new one is at the baseline commit. Asking again for the same attempt returns its tree with the commits it already has.
- `exit 3`: the repo is not Sindri-profiled and nothing was made. Run the second block.
- Any other exit: stop and show the message. Sindri names its reason by code. `SND-WT-008` means the repo lacks the baseline commit. `SND-WT-005` means a quota is full. An agent session holds at most 3 trees, and one repo holds at most 12 from everyone together. A CLI that can read the human token is no agent session, so it meets only the 12.

Only after `exit 3`, run the git fallback as a **separate** Bash call. Never join the two blocks: the worktree hook reads the whole text of a Bash call before it runs. In a profiled repo it denies a call that holds a `git worktree add` anywhere, so the helper would never start. Shell variables don't survive between calls, so this block sets its own:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
WT=$("$SHARED_DIR/worktree-path.sh" <branch with each / as ->) && git worktree add -b <branch> "$WT" <baseline-commit> && echo "$WT"
```

It prints the worktree's path. `worktree-path.sh` keeps every skill's worktrees under one root per repo (`AW_WORKTREE_ROOT`, or `.agentic-workflow/worktrees.json`, or `~/repos/aw-wt/<repo>`).

A fresh worktree has no installed dependencies. If the implementer needs them to run the check,
install once per worktree under `locked`.

Every implementer is a **Spawn a subagent** of type `lean-coder`. Its brief contains:

- `Goal:` make the frozen check pass by fixing <the confirmed cause / its area / its hypothesis>;
- `Acceptance criteria:` the check passes, the check file is untouched, the fix is committed on the
  worktree's branch, the working tree is clean, and no commit message uses a closing keyword (`Fixes`, `Closes`,
  `Resolves` before an issue id): the outcome is not known yet;
- `Proof command:` the check command under the lock, spelled out in full because the subagent's
  shell has none of the Setup block (and may be zsh): paste the Setup block's `TK=` line and `locked`
  function definition, then `locked <check command…>` (UI: the implementer runs ui-evidence against its worktree
  only to iterate, and under Sindri with `UI_EVIDENCE_WORKTREE` set to that worktree; the recorded run is yours);
- whether the worktree needs a one-time dependency install (say so explicitly; the agent otherwise
  won't install);
- the reuse check: before it creates a new file, helper, hook, query, schema or shared constant, it follows part 1 of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/reuse-gate.md` (Sindri `context_query` and `context_neighbors`, then `rg` in `packages/` and the sibling folders) and reports each `reused <symbol>` or `new <symbol>: <why distinct>` line in its final reply, for `resolution.md`;
- the handoff block (Failure class, Invariant, Affected scope, Prevention decision, Mitigation, Proof) verbatim, and
  the instruction to ask the prevention question in `$SHARED_DIR/prevent-the-class.md` and build the chosen mechanism
  beside the instance fix, with its own proof (a second representative bad instance rejected, or more than one case
  run), reported in the commit message or its final reply. The frozen check is never edited for it; a mechanism that
  needs test, fixture or config changes goes through `--allow-test-changes --reason` as below, and one that cannot
  fit the task's scope is named as a follow-up, not skipped silently;
- the sweep: every surface and variant listed in the handoff's Sweep section that is not yet `fixed`, with the instruction to fix those that share the cause within the allowed scope and to report each row's status (`fixed`, `not affected (why)` or `follow-up <link>`) in its final reply. A sibling that shares the cause and is left alone needs a follow-up row, never silence;
- the Affected scope: the files the confirmed cause and the sweep allow it to touch (the cause-site files, their direct callers and the sibling surfaces from the sweep). Anything else is out of scope and the implementer says so in its reply instead of editing it;
- when the bug damaged stored data, the **data repair** rules below;
- the ticket brief (verbatim) and expected behaviour, and the handoff path;
- on a retry: the previous candidate's diff and the exact failure reasons (failed steps/assertions,
  and the judge's `reasons`);
- run heavy checks once per commit, under the lock, not per edit.

When a candidate's implementer (in mode C, the **last** area's implementer) finishes:
`bugfix-state record-candidate --state "$STATE" --branch <branch> --cwd <worktree> [--hypothesis <n>]`
— once per candidate; `--hypothesis` is required in mode B. The helper reads the commit from
`--cwd`, and refuses a clean tree that is not a real change on top of the baseline. If the fix touches
the check (or its directory), tests, fixtures, snapshots or test-runner config, the helper refuses
(build and lock files need no flag). If the change is needed and does not weaken the check, re-run
with `--allow-test-changes --reason "<why>"`; the reason is recorded. If it would weaken the check,
send the implementer back to fix the code instead.

**Push every attempt.** Right after `record-candidate`, whatever the check and the judge say later, run
`git -C "$REPO" push origin <branch>` (under Sindri `git push origin <branch>:refs/heads/<branch>`). A commit that
lives only in a local worktree is lost with the run. Skip it only when the person said not to push, or under
`AW_GIT_MODE=readonly` (print it under `Would run:`). A refused push doesn't stop the run: say so in `resolution.md`
and in `summary`.

### Data repair

When the handoff says the bug damaged stored records (its Sweep has a data row with a count above zero, or the Root Cause says rows were written wrong), the repair is part of the fix, not a separate favour. Run `bash "$SHARED_DIR/repo-config.sh" get repo dataRepair --json`:

- `mechanism` is the form the repair takes (for example a migration in the repo's own stack). Use it, in the same stack and with the same runner as the code.
- `never` lists forms that are refused (for example a raw SQL file or a console UPDATE). A candidate that carries one goes back to Phase 4 with that reason: "the repo forbids <form>; write it as <mechanism>".
- Every repair carries a **dry-run count** (how many rows it would change, from the read-only query of the sweep), and runs `validator` after it when `validator` is set. Run the repair and its `validator` against a local or dev database, never a shared one. The count and the validator's output go in `resolution.md`.

No `dataRepair` (no file, or no key): the repair is a migration in the repo's own migration system when it has one; say in `resolution.md` that no policy was configured, and still give the dry-run count.

## Phase 5 — Evaluate

Evaluate candidates **one at a time in the main checkout**, where dependencies and the running app
already are. The candidate's branch stays checked out in its worktree, so detach at its commit:

0. **Scope-drift stop.** Before evaluating, compare the candidate's changed files (`git -C "$REPO" diff --name-only <baseline-commit> <candidate commit>`) with the Affected scope you gave the implementer (cause-site files, their direct callers, the sweep's sibling surfaces, the repair file when data repair applies; the tests and lock files the helper already allows). A file outside it: stop, do not run the check, and tell the person in plain words which file, which module it belongs to and why the fix seems to need it. **Ask the user** whether the scope grows or the implementer redoes it. If they widen it, add the file to the Affected scope in `resolution.md` and go on.
1. `git -C "$REPO" checkout --detach <candidate commit>`
2. Re-run the **same** check:
   - UI: restart the app from `$REPO` with the project's run recipe (`/run` or its dev command), run
     Phase 3's **stack preflight**, then
     `locked bugfix-state run-ui --state "$STATE" --check .ui-evidence/<ticket-slug>.json --cwd "$REPO"`.
     Rebuilding the served app from the detached checkout is what makes the recorded `appBuild` true —
     the helper can check the commit label, not what the server is running.
   - Test: the exact baseline `run-test` command, with `--cwd "$REPO"`.
3. `bugfix-state record-run <candidate> --state "$STATE" --evidence <evidence>`
   (refused for a broken run: repair the selector and re-run — it doesn't cost an attempt).
4. If the run **passed**: `bugfix-state judge <candidate> --state "$STATE"`. The helper builds the
   input from state (ticket text verbatim, the snapshotted root cause, a description of the frozen
   check, the diff stat), runs `judge resolution-check` itself, and records that decision — once per
   candidate, so the verdict it gets is the verdict that counts.
   - `decision` `resolved` / `partial` / `unresolved`, with the judge's `reasons` → use them below.
   - `decision: escalated` → nothing was recorded; run `judge` on the candidate once more. A second
     escalation comes back as `unresolved` (reason code `escalated:...`): use it like any
     `unresolved` and continue. No human step. The helper never records "resolved" without a
     `resolved` judge decision.
   - Refused "judge failed" (exit 3, unavailable) → nothing was recorded; retry with backoff (up to
     3 tries; `judge health` for the cause), then `advance report --unresolved`. Same for `run-ui`.
   - A `judge` call that died (no answer recorded) → `resume` says to ask once more; if asked twice
     with no answer and `judge why` shows no process still running, `start-attempt --abandon-judge`.
5. **Sweep and prevention check** (yours, separate from the judge, which still judges only the reported problem): the candidate
   either ran the mechanism's own proof from the handoff block, or its Prevention decision is "existing guard
   <which>" or "deferred: <link>". A candidate with none of these goes back to Phase 4 with that reason. When no attempt can follow
   (the cap is reached, or the helper refuses one after a deploy-only `partial`), don't send it back: file the follow-up,
   write the decision as `deferred: <link>` and report the candidate. Also write
   `$STATE/sweep.md` now: the "Where else we checked" table (every row `fixed`, `not affected (why)` or `follow-up <link>`)
   and a `## Prevention decision` section whose first words are `existing guard`, `new mechanism` or `deferred`. Phase 6
   hands this file to the helper, which refuses a decision that starts with anything else, and a resolved report with an empty table unless the decision is
   `existing guard` or `deferred`. This never changes the frozen check and never replaces the judge's decision.
6. `git -C "$REPO" checkout bugfix/<ticket-slug>` before the next candidate or phase.

Outcome:

- A candidate with a passing run, a `resolved` decision **and** a satisfied prevention check → Phase 6. With two eligible B
  candidates, pick the smaller diff and say why.
- `partial` / `unresolved` / a failing run → back to Phase 4 with the failure reasons.
- Every reason of a `partial` verdict starts with `Only provable after deploy:` → no attempt can add to it: Phase 6
  with that candidate, as partial. The helper refuses another attempt. In mode B evaluate the other candidate first: it
  may resolve the ticket.
- Attempt cap reached (the helper refuses a 6th) → Phase 6. When the last attempt has a passing run that the judge
  called `partial`, report that candidate (partial; two in mode B: the smaller diff). Otherwise report unresolved.
  The helper refuses `--unresolved` while such a candidate is there. The same holds for any other stop after it.
  A `partial` candidate of an earlier attempt is never reported: when the last attempt's run fails, the outcome is
  unresolved, and the helper refuses the earlier candidate.
- Outside a meta lane, remove every worktree except the winning candidate's once it is evaluated
  (`git -c status.showUntrackedFiles=all worktree remove <path>`, then `"$SHARED_DIR/sindri-worktree.sh" forget <path>`: in a profiled repo that drops
  Sindri's record of the tree; elsewhere it does nothing). If git refuses, the tree holds changes: keep it, name it in the report,
  and don't use `--force`. In a meta lane (`AW_META_TEAM` and `AW_META_LANE` both set) only meta removes
  worktrees: leave them, and once each losing one is evaluated tell the team's meta by path and branch
  ("evaluated, lost: <path> on bugfix/<ticket-slug>-a<n>, free to remove"); meta picks how to remove it.
  Keep the branches until the ticket closes either way.

## Phase 6 — Report

1. `bugfix-state advance report --state "$STATE" --candidate <id> --sweep "$STATE/sweep.md"` (resolved or partial: the helper takes the status from the recorded verdict) or `--unresolved`. A refusal with AW-BUGFIX-024 means the sweep file is missing, empty or has a row without a valid status: finish the sweep (Phase 5 step 5) and run it again.
2. Write `$STATE/resolution.md`: ticket (id, title, link), root cause, the fix branch and commits,
   before/after evidence paths, the judge decision id and reasons, attempts and modes used, and the "Where else we checked" table copied from `$STATE/sweep.md`, the bug and the fix in product words (Phase 2 step 6), the data repair's dry-run count and validator output when it applies, and the three resolution lines from `$SHARED_DIR/prevent-the-class.md` (Original bug, Class prevention, Deferred). For an
   unresolved outcome, list every candidate with why it failed.
3. **Ask the user** before posting anything: offer to post `resolution.md` to the Linear issue with
   `mcp: linear/save_comment`. Screenshots and traces follow `ui-evidence`'s publish rules (local runs
   use seeded data; upload directly without a provenance block).
4. Outside a meta lane, remove the winning candidate's worktree (`git -c status.showUntrackedFiles=all worktree remove <path>`, then
   `"$SHARED_DIR/sindri-worktree.sh" forget <path>`; the branch and commit stay) — git won't check out a branch that another worktree holds, so `/shipRelease` could
   not use it. Then `git -C "$REPO" checkout bugfix/<ticket-slug>`. In a meta lane (`AW_META_TEAM` and
   `AW_META_LANE` set) don't remove it: ship from that worktree, where the branch is checked out; the tree
   goes away through meta's merge and close triggers or a sweep meta runs.
4a. **Duplicate gate, before any push and before you spawn `shipRelease`.** Run part 2 of `$SHARED_DIR/reuse-gate.md` against the winning branch: set its `REPO` to the winning worktree (or `$REPO` once it is checked out) and its `BASE` to `baseline.commit` from `bugfix-state status`. A blocking or issue logic duplicate goes back to the implementer to collapse into the existing helper, as a new commit that keeps the frozen check passing; or it gets an `intentional` disposition with a reason. Add the gate's state and each disposition to `resolution.md`. An `unavailable` answer is written down, never a pass. Under Sindri this runs before the push in the Push bullet above.
5. **Ship a partial fix as a draft.** For `partial`, do not run `shipRelease`: push the winning branch and open a
   **draft** PR with `gh pr create --draft --body-file <body.md>` (under Sindri: see below), unless the person said not
   to. The body follows `$SHARED_DIR/pr-body.md` and adds a `## Not proven` section: every reason of the judge
   verdict, one bullet each, in the judge's words. Neither the title, the body nor a commit message may close the
   issue on merge: write `Related to <id>`, never `Fixes`, `Closes` or `Resolves`. Check it before `gh pr create`;
   any line this prints must be reworded (a commit message needs a new commit history, so say it in the PR and tell
   the person):
   ```bash
   { cat <body.md>; echo "<title>"; git -C "$REPO" log --format=%B <baseline-commit>~1..<candidate commit>; } |
     grep -nEi '\b(clos(e[sd]?|ing)|fix(es|ed|ing)?|resolv(e[sd]?|ing)|complet(e[sd]?|ing))\b:?[[:space:]]+([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)?(#[0-9]+|[A-Z][A-Z0-9]*-[0-9]+|https?://)'
   ```
   The range is the pushed commits (the check's commit and the candidate's), not `HEAD`: `$REPO` is on
   `bugfix/<ticket-slug>` by now. Keep the issue id out of the title. Linear also links a PR by an id in its branch
   name: when the branch carries one (`bugfix/<ticket-slug>`), say in the report that Linear may still move the issue
   on merge.
6. **Ship (default).** A resolved fix ships unless the person said not to. An explicit "do not open a PR" or "stop at the branch" wins over everything here.
   - **Spawn a subagent** (tier: default) whose brief is **Invoke skill `shipRelease`** with args `--no-deploy --skip-docs` for the winning branch. Outside a meta lane it runs in the main checkout; in one, in the worktree that holds the branch.
   - `shipRelease` opens the PR and runs `/prChampion` on it (one review, then the watch until all four HEAD gates hold). `--no-champion` passes on to it.
   - The subagent answers with the PR link and one line: `merge-ready at <sha>`, `held as draft at <sha>`, or a blocker. Prompt the person once, at that line, with the before and after proof from `resolution.md` and the check counts.
   - Merging stays the person's call. After the merge, offer `/landAndDeploy`.
7. **After the merge and deploy** (when the person comes back with "deployed", or `/landAndDeploy` finished): re-check the reported URL or entity with the same check or a fresh look and say what you saw. Then, with the person's OK (**Ask the user**), close the tracker issue and file each follow-up row of the sweep to `tickets.followUpTeam` in state `tickets.followUpState` (`bash "$SHARED_DIR/repo-config.sh" get repo tickets --json`; no config: file them where the ticket lives and say where).

Report to the user:

```
Bug fix orchestration complete.
Ticket: {id} — {title}
Status: {resolved | partial | unresolved}
Root cause: {one line}
Fix: {branch} @ {commit}   (attempts: {n}/5, modes: {A|B|C…})
Check: {ui-evidence script | test} — failed before, {passed | failed} after
Judge: {decision} ({decision id})
Original bug: {the frozen check's before and after, and the judge's verdict}
Class prevention: {what was built and its proof | existing guard <which> | none built}
Deferred: {follow-ups with links | none}
In product words: {screen, variant, who sees what, before -> after}
Where else we checked:
| Surface | Variant | Status |
|---|---|---|
| ... | ... | fixed / not affected (why) / follow-up <link> |
Data repair: {dry-run count, validator result | not needed}
Environments: {one row per name in repo.json `environments`: reproduced? fixed? | not configured}
Shipped: {PR link, stopped before merge | not shipped: why}
Report: {STATE}/resolution.md
```

The Environments rows come from `bash "$SHARED_DIR/repo-config.sh" get repo environments --json` (an ordered list of names). For each name write `reproduced: yes|no|not checked` and `fixed: yes|no|not checked`, so it is clear which environment is broken. No config: leave the line as `not configured`.

## Under Sindri (`AW_RESULT_SKILL=bugFixOrchestrator`)

Only when the Result block's gate printed `AW_RESULT_SKILL=bugFixOrchestrator`; a person's run is unchanged. A Sindri Step runs in one worktree, in a sandbox where `git worktree add`, `git fetch`, `git branch -D` and any branch outside the run's prefix are refused, so:

- **Prefix.** `PREFIX="${AW_SINDRI_BRANCH%/work}"`. Name the working branch `$PREFIX/fix`, each candidate `$PREFIX/a<attempt>` (mode B: `$PREFIX/a<attempt>-h<hypothesis#>`). Never `bugfix/<ticket-slug>`.
- **One implementer at a time, in this worktree.** No `git worktree add`: create each candidate with `git checkout -b $PREFIX/a<attempt> <baseline-commit>` and run the implementers one after the other (mode B's two implementers run in sequence, each from the baseline commit). Skip the worktree removals; the Step's worktree goes with the run.
- **Push.** After Phase 6, with `status` `resolved` or `partial` (a partial one follows Phase 6 step 5 for its body): `git push origin <winning branch>:refs/heads/$AW_SINDRI_BRANCH`, open it as a **draft** PR with `gh pr create --draft --body-file <body.md>` and put its URL in `pr`. Write `<body.md>` from the template in `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/pr-body.md` (read it): the repo's own PR template wins, and the report in `resolution.md` goes into its Agent Notes, never in place of its headings. When the repo has `scripts/ci/check-pr-description.mjs`, run `node scripts/ci/check-pr-description.mjs --body-file <body.md>` and fix every error before `gh pr create`. With `unresolved`: open nothing, leave `pr` out (the attempts are already pushed). A Sindri Step never runs the PR champion loop: Sindri's workflow owns the review, address and ready Steps on this PR. Then `git checkout --detach` so the next Step (addressReview) can check the branch out in its own worktree.
- **No Linear offer.** Skip Phase 6 step 3 and say in `summary` that nothing was posted to Linear.
- **Questions become `waiting`.** The three asks (no clear expected behaviour in Phase 1, the check passed so the bug is not reproduced in Phase 3, the check script is broken after one repair) go in `waiting` as the output contract describes, in place of AskUserQuestion. The dirty-tree preflight in Phase 3 is not an ask here: the Step's tree is clean, and if it is not, stop as `unresolved` and say why in `summary`.
- **No ship chain**: the push and PR above are the ship step; skip Phase 6 step 6's chain and step 7.
- **Blocked stack preflight** (Phase 3 and Phase 5): put it in `waiting` as one line, `<failure>. <what the owner does>; resumes at <phase>`, with `status` `unresolved` and the same line in `summary`. The state keeps its phase.
- **Stop-and-close** (Phase 2 step 5): the question to the person goes in `waiting`; with nothing to post, end with `status` `unresolved` and say "closed as designed" in `summary`.
- **Scope-drift stop** (Phase 5 step 0): the question goes in `waiting`.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/shipRelease` — runs by default after a resolved fix (Phase 6 step 6); use it directly when the person stopped at the branch
- `/review` — review the fix before shipping
- `/rootCause` — if unresolved, re-investigate with what the failed attempts ruled out

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/bugFixOrchestrator-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=bugFixOrchestrator`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`bugFixOrchestrator`), `artifacts` (absolute paths: `<state>/resolution.md` and the fix branch's changed files), `summary` (one line),
plus `status` (`resolved | partial | unresolved`: the `status` that `advance report` printed, never a judge decision of an earlier attempt); `branch` (fix branch); `commit` (fix commit sha); `judge_decision` (the judge's decision id); `pr` (the draft PR's URL, only under `AW_RESULT_SKILL` and only when `status` is `resolved` or `partial`; otherwise absent). `summary` is shown on the card when the run stops, so for anything but `resolved` it says why.

```aw-result
{
  "skill": "bugFixOrchestrator",
  "status": "resolved",
  "branch": "sindri/inst-7/1/work",
  "commit": "9e4a184bfe0c2d1f6a3b7c5d8e9f001122334455",
  "judge_decision": "jd_01HZX3",
  "pr": "https://github.com/acme/api/pull/412",
  "artifacts": ["/home/u/.agentic-workflow/bugfix/acme-api/eng-123/resolution.md"],
  "summary": "Fixed average() dividing by len+1; the regression test fails before and passes after, judge resolved."
}
```

Under `AW_RESULT_SKILL`, a run that ends with no pull request adds `report` (`kind`: `done`, `waiting`, `blocked` or `ready_local`; `summary`; see [`report`](../_shared/output-contract.md#report-ending-without-a-pull-request)). Never invent a `pr`.

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
