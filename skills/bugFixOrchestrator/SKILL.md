---
name: bugFixOrchestrator
description: "Drive a bug ticket (Linear ID/URL or pasted text) through /rootCause, implementer subagents, before/after check proof, and judge resolution-check."
argument-hint: "<linear-issue-id-or-url | pasted ticket text> [--handoff <path>] [--no-champion]"
allowed-tools: Bash(git *), Bash(bugfix-state:*), Bash(ui-evidence:*), Bash(bash *), Bash(source *), Bash(locked *), Bash(command *), Bash(SHARED_DIR=*), Bash(TK=*), Bash(REPO=*), Bash(STATE=*), Bash(echo *), Bash(mkdir *), Bash(cat *), Agent, Read, Write, Glob, Grep, Skill, AskUserQuestion, mcp__claude_ai_Linear__get_issue, mcp__claude_ai_Linear__save_comment
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Bug Fix Orchestrator

You are the **orchestrator**. Never edit product code yourself: dispatch, read evidence, and decide. A ticket is resolved **only** when (1) the exact check that failed on unfixed code passes on fixed code, and (2) `judge resolution-check` (invoked solely via `bugfix-state judge`) returns `resolved`. A passing check that the judge calls `partial` ships as a draft PR naming what is unproven (Phase 6).

Every state transition goes through `bugfix-state`, which refuses invalid steps (exit 3 `refused:`, exit 2 usage, exit 1 bad input). Never edit `state.json` or write evidence files yourself. Keep logs out of this session (`_shared/thin-orchestrator.md`): read only printed `evidence` paths and verdict lines. Every subagent brief must include explicit `Goal:`, `Acceptance criteria:`, and `Proof command:` lines.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused, or a question back to the user. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Setup & Resume

Re-run at the top of each shell call (shell state does not persist):

```bash
command -v bugfix-state >/dev/null || { echo "run ./setup.sh from the agentic-workflow checkout"; exit 1; }
TK="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}"
SHARED_DIR="$TK/skills/_shared"
bash "$SHARED_DIR/require-scripts.sh" "$TK/skills/bugFixOrchestrator" scripts/locked.sh || exit 3
source "$SHARED_DIR/repo-slug.sh"
locked() { bash "$TK/skills/bugFixOrchestrator/scripts/locked.sh" "$@"; }
REPO="$(git rev-parse --show-toplevel)"
STATE="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bugfix/$REPO_SLUG/<ticket-slug>"
mkdir -p "$STATE"
```

- **Resume first:** if `$STATE/state.json` exists, run `bugfix-state resume --state "$STATE"` and follow its `next` action (check detached HEAD before running).
- **Locking, recovery & refusals:** run every test, `ui-evidence`, or install through `locked <cmd…>`. If you hit frozen-env drift (`AW-BUGFIX-014`), busy locks (exit 73/75), refusals, or optional `repo.json` config keys, read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/bugFixOrchestrator/references/state-cli.md`.

## Phase 1 — Intake

1. Linear ID/URL → `mcp: linear/get_issue`; else use pasted text (`--handoff <path>` is not ticket text).
2. Write `$STATE/ticket.json` (`source`, `id`, `title`, verbatim `brief`, `expected`, `actual`). If expected behaviour is unclear, **Ask the user** once.
3. Run `bugfix-state init --state "$STATE" --ticket "$STATE/ticket.json"`.
4. If the ticket has an ID, run `bash "$SHARED_DIR/prior-work.sh" <ticket>`. Continue from valid prior work (`origin/<branch>`) or record in `resolution.md` why you did not.

## Phase 2 — Investigate

1. **Handoff reuse:** if `--handoff <path>` points to a readable handoff with `status: diagnosed` (strip any wrapper tag, use only the path), reuse it as `handoff_path`. Otherwise **Spawn a subagent** (tier: `default`) running **Invoke skill `rootCause`** with `--investigate-only --depth 1 "<symptom>"`, returning only `handoff_path`, `status`, and a ≤3-line summary.
2. Run `bugfix-state advance investigate --state "$STATE" --evidence <handoff_path>` (`null` → stop unresolved). On refusal (not `diagnosed` / insufficient hypotheses), re-run `/rootCause` once with more context, else stop unresolved.
3. Confirm the handoff includes the `$SHARED_DIR/prevent-the-class.md` block (Failure class, Invariant, Affected scope, Prevention decision, Mitigation, Proof); send `/rootCause` back once if missing.
4. **Classification gate:** if `## Classification` says Baseline `matches baseline` / `differs (intended)` or Origin `as designed`, stop before Phase 3, draft the ticket reply with evidence, **Ask the user** about posting/closing, and run `bugfix-state advance report --state "$STATE" --unresolved`.
5. **Explain in product words:** tell the user (and later `resolution.md`) which screen, variant, who sees what, before → after (no file names). For mechanisms with >2 steps, add a diagram using `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/diagram-formats.md` (tldraw per user rules, else Mermaid; never default to a flowchart).
6. **Concurrency / race bugs:** accept a `formal-verify` counterexample trace as root-cause proof alongside Phase 3's failing check (record `report.md` and post-fix `--rerun` in `resolution.md`; else write `Formal check: skipped (not a race, ordering or state-machine bug)`).

## Phase 3 — Reproduce (Must FAIL First)

Preflight: `git -C "$REPO" status --porcelain` must be empty (**Ask the user** if dirty). Cut `git checkout -b bugfix/<ticket-slug>` (if stacked on another PR, save `git -C "$REPO" rev-parse HEAD > "$STATE/red-base"` first).

Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/bugFixOrchestrator/references/checks-and-worktrees.md` for the exact **UI bug** (`ui-evidence` stack preflight + `qa-runner` + `locked bugfix-state run-ui`), **Desktop UI bug** (`desktop-run` via `run-test`), and **Anything else** (`lean-coder` regression test + `locked bugfix-state run-test`) protocols.

Advance: `bugfix-state advance reproduce --state "$STATE" --evidence <evidence> --check <script-or-test-file> --cwd "$REPO"` (add `--red-base "$(cat "$STATE/red-base")"` when stacked).
- Check passed → bug not reproduced (**Ask the user**). Broken script → repair once via `qa-runner`, else **Ask the user**.
- From here the check is **frozen**; implementers must never edit it.

## Phase 4 — Fix

Choose mode and run `bugfix-state start-attempt --state "$STATE" --mode <A|B|C>`:
- **B (competing):** prior attempt failed (or unconfirmed cause on attempt 1) AND ≥2 open hypotheses → 2 parallel implementers on different hypotheses in separate worktrees.
- **C (split):** confirmed cause spans multiple areas → sequential implementers on one worktree.
- **A (single):** otherwise → 1 implementer in 1 worktree.

Read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/bugFixOrchestrator/references/checks-and-worktrees.md` for worktree creation (`sindri-worktree.sh` then separate-call `worktree-path.sh` fallback), the complete `lean-coder` brief requirements (reuse check, prevent-the-class mechanism + proof, sweep rows, Affected scope, no closing keywords in commits), and data repair rules.

After each candidate finishes:
- `bugfix-state record-candidate --state "$STATE" --branch <branch> --cwd <worktree> [--hypothesis <n>]` (if tests/fixtures touched legitimately without weakening the check, re-run with `--allow-test-changes --reason "<why>"`).
- **Push every attempt:** `git -C "$REPO" push origin <branch>` (under Sindri: `git push origin <branch>:refs/heads/<branch>`; skip only if asked not to push or `AW_GIT_MODE=readonly`).

## Phase 5 — Evaluate

Evaluate candidates one at a time in `$REPO`:

0. **Scope-drift stop:** diff changed files against Affected scope; any out-of-scope file stops before running checks (**Ask the user** whether to widen scope or redo).
1. `git -C "$REPO" checkout --detach <candidate commit>` and re-run the **exact** frozen check (UI: rebuild/restart app + stack preflight + `run-ui`; Test: baseline `run-test` with `--cwd "$REPO"`).
2. `bugfix-state record-run <candidate> --state "$STATE" --evidence <evidence>`.
3. If passed: `bugfix-state judge <candidate> --state "$STATE"`. On `escalated`, retry once; on unavailable, retry up to 3× with backoff then `advance report --unresolved`.
4. **Sweep & prevention gate:** verify the candidate proved its prevention mechanism (or `existing guard <which>` / `deferred: <link>`), else send back to Phase 4 (unless at attempt cap / deploy-only partial). Write `$STATE/sweep.md` ("Where else we checked" table + `## Prevention decision` starting with `existing guard`, `new mechanism`, or `deferred`).
5. `git -C "$REPO" checkout bugfix/<ticket-slug>`.

**Outcome routing:** passing + `resolved` + prevention satisfied → Phase 6 (pick smaller diff on 2 winners). `partial` with all reasons starting `Only provable after deploy:` → Phase 6 as `partial`. Attempt cap (5) reached → Phase 6 with last-attempt `partial` candidate if any, else `unresolved`. Otherwise return to Phase 4 with failure reasons.

**Worktree cleanup:** outside a meta lane (`AW_META_TEAM` / `AW_META_LANE` unset), remove losing worktrees via `git -c status.showUntrackedFiles=all worktree remove <path>` then `"$SHARED_DIR/sindri-worktree.sh" forget <path>` (never `--force`). In a meta lane (`AW_META_LANE` set), leave worktrees alone and notify meta: `"evaluated, lost: <path> on bugfix/<ticket-slug>-a<n>, free to remove"`.

## Phase 6 — Report & Ship

1. `bugfix-state advance report --state "$STATE" --candidate <id> --sweep "$STATE/sweep.md"` (or `--unresolved`).
2. Write `$STATE/resolution.md` (ticket, root cause, branch/commit, before/after evidence, judge decision/reasons, attempts/modes, sweep table, product-words summary, data repair results, and `Original bug` / `Class prevention` / `Deferred` lines).
3. **Ask the user** before posting `resolution.md` to Linear (`mcp: linear/save_comment`).
4. Outside a meta lane (`AW_META_LANE` unset), remove the winning worktree (`git -c status.showUntrackedFiles=all worktree remove <path>`, then `"$SHARED_DIR/sindri-worktree.sh" forget <path>`) and `git -C "$REPO" checkout bugfix/<ticket-slug>` (in a meta lane, ship from that worktree).
5. **Duplicate gate** (before any push/`shipRelease`): run `$SHARED_DIR/reuse-gate.md` part 2 (`BASE` = `baseline.commit`); collapse blocking/issue duplicates or record `intentional` disposition.
6. **Ship:**
   - **`partial`:** push winning branch and open a **draft** PR with `## Not proven` listing judge reasons and zero closing keywords (`Fixes`/`Closes`/`Resolves`) — check script in `references/checks-and-worktrees.md`.
   - **`resolved` (default unless user stopped at branch):** **Spawn a subagent** (tier: `default`) running **Invoke skill `shipRelease`** with `--no-deploy --skip-docs` (forward `--no-champion` if set). Prompt the user once at `merge-ready at <sha>` with before/after proof; merging stays the user's call.
7. **Post-deploy:** when deployed, re-check the symptom, then with user OK close the ticket and file deferred sweep follow-ups.

Print the summary block (`Ticket`, `Status`, `Root cause`, `Fix`, `Check`, `Judge`, `Original bug`, `Class prevention`, `Deferred`, `In product words`, `Where else we checked` table, `Data repair`, `Environments` from `repo.json` or `not configured`, `Shipped`, `Report`).

## Under Sindri (`AW_RESULT_SKILL=bugFixOrchestrator`)

When the gate prints `AW_RESULT_SKILL=bugFixOrchestrator`, read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/bugFixOrchestrator/references/checks-and-worktrees.md` § "Under Sindri": use `$PREFIX/fix` and `$PREFIX/a<attempt>` sequentially in one worktree (no `git worktree add`), push to `refs/heads/$AW_SINDRI_BRANCH`, open a draft PR via `_shared/pr-body.md` (and `check-pr-description.mjs` if present), skip Linear/shipRelease, and turn user asks or blocked stack preflights into `"waiting"`.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`. Under `readonly`, make no branch, worktree, commit, push, PR, or comment; print commands under `Would run:`.

## Next steps

- `/shipRelease` — ship if the user stopped at the branch
- `/review` — review the fix before shipping
- `/rootCause` — re-investigate if unresolved

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file (Write tool) and all outputs first; then open your final reply (after the last tool call) with the same JSON as a fenced `aw-result` block before any prose or `## Next steps`. Path is `$AW_DIR/results/bugFixOrchestrator-<timestamp>.json`, or `AW_RESULT_FILE` under `AW_RESULT_SKILL=bugFixOrchestrator` (where questions go in `"waiting": "<one-line question>"`, never `AskUserQuestion`, and non-PR stops add `report` per [output-contract.md](../_shared/output-contract.md#report-ending-without-a-pull-request)).

Keys: `skill` (`bugFixOrchestrator`), `artifacts`, `summary`, `status` (`resolved | partial | unresolved`), `branch`, `commit`, `judge_decision`, `pr` (Sindri resolved/partial only).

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

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
