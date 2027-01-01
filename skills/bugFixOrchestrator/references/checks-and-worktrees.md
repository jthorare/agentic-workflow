# Bug Fix Orchestrator Reference: Checks, Worktrees, Briefs & Sindri Mode

Loaded on demand during Phases 3, 4, 6, and Sindri execution of `skills/bugFixOrchestrator/SKILL.md`.

## Phase 3 Check Recipes

### UI Bug (Web)
1. Confirm `command -v ui-evidence`, then run **stack preflight** from `$REPO`:
   ```bash
   if [ "${AW_RESULT_SKILL:-}" = bugFixOrchestrator ]; then export UI_EVIDENCE_WORKTREE="$(git -C "$REPO" rev-parse --show-toplevel)"; fi
   MAIN="$(dirname "$(git -C "$REPO" rev-parse --path-format=absolute --git-common-dir)")"
   CONFIG="$MAIN/.agentic-workflow/ui-evidence/.ui-evidence.local.env"
   if [ -z "${UI_EVIDENCE_CONFIG:-}" ] && [ ! -f "$REPO/.agentic-workflow/ui-evidence/.ui-evidence.local.env" ] && [ -f "$CONFIG" ]; then export UI_EVIDENCE_CONFIG="$CONFIG"; fi
   ui-evidence doctor
   ```
   Never print `.ui-evidence.local.env`. Unhealthy stack or `preflight blocked` is a missing prerequisite (do not `advance report --unresolved`; print failure lines, remediation, and resume point).
2. **Spawn a subagent** (`qa-runner`, read-only) with `rootCause` repro steps and route map; every `expectedState` must reflect the ticket's **expected** behaviour.
3. Write script to `$REPO/.ui-evidence/<ticket-slug>.json`, commit, and run:
   `locked bugfix-state run-ui --state "$STATE" --check .ui-evidence/<ticket-slug>.json --cwd "$REPO"`.

### Desktop UI Bug
Read `$TK/skills/_shared/desktop-evidence.md`. Run `locked bugfix-state run-test --state "$STATE" --check <manifest> --cwd "$REPO" -- ui-evidence desktop-run <manifest> <run-dir> --screens <names>` (reuse exact command and `<run-dir>` across runs; copy `<run-dir>/summary.json` and `side-by-side.png` out after each run). Only exit 2 reproduces a UI bug (1/4 is broken). State-only bugs belong under **Anything else**.

### Anything Else (Test)
1. **Spawn a subagent** (`lean-coder`) to add and commit **only** a failing regression test (prefer dedicated test dir `tests/`/`__tests__/`/`spec/` so product files aren't in the check's protected dir).
2. Run: `locked bugfix-state run-test --state "$STATE" --check <test-file> --cwd "$REPO" -- <exact test runner command>`. Never wrap in `sh -c` / `node -e` / `grep`.

## Phase 4 Worktree Creation & Implementer Brief

Branch name: `bugfix/<ticket-slug>-a<attempt>` (mode B: `-h<hypothesis#>`). Cut from `baseline.commit` (`bugfix-state status`).

1. Ask Sindri first in its own Bash call:
   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   "$SHARED_DIR/sindri-worktree.sh" create <branch> <baseline-commit>; echo "exit $?"
   ```
   `exit 0` → use printed path. `exit 3` (not Sindri-profiled) → run fallback in a **separate** Bash call (never combine, because the worktree hook inspects full command text):
   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   WT=$("$SHARED_DIR/worktree-path.sh" <branch with each / as ->) && git worktree add -b <branch> "$WT" <baseline-commit> && echo "$WT"
   ```
   Any other exit (`SND-WT-005`/`008`) → stop and report. Install worktree dependencies once under `locked` if needed.

2. **Implementer (`lean-coder`) brief must include:**
   - `Goal:`, `Acceptance criteria:` (frozen check passes, check file untouched, committed, clean tree, zero closing keywords `Fixes`/`Closes`/`Resolves`), and `Proof command:` (full `TK=` + `locked` function + `locked <check command>`).
   - Whether one-time dependency install is needed.
   - Reuse check (`_shared/reuse-gate.md` part 1: `context_query`/`context_neighbors` + `rg`; report `reused <symbol>` or `new <symbol>: <why distinct>`).
   - Handoff block verbatim + build chosen prevention mechanism + proof (without editing frozen check).
   - Sweep rows not yet `fixed` (report `fixed`, `not affected (why)`, or `follow-up <link>`).
   - Explicit `Affected scope` (cause-site files, direct callers, sweep siblings).
   - Ticket brief verbatim, expected behaviour, handoff path, and (on retry) prior diff + failure/judge reasons.
   - **Data repair** (when bug damaged stored records): read `repo.json` `dataRepair` (`mechanism`, `never`, `validator`); run dry-run count + validator against local/dev DB only; reject forbidden `never` forms.

## Phase 6 Partial PR Closing-Keyword Check

Before opening a `partial` draft PR, verify zero closing keywords appear in body, title, or commits:

```bash
{ cat <body.md>; echo "<title>"; git -C "$REPO" log --format=%B <baseline-commit>~1..<candidate commit>; } |
  grep -nEi '\b(clos(e[sd]?|ing)|fix(es|ed|ing)?|resolv(e[sd]?|ing)|complet(e[sd]?|ing))\b:?[[:space:]]+([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)?(#[0-9]+|[A-Z][A-Z0-9]*-[0-9]+|https?://)'
```

Reword any match (`Related to <id>`). Keep issue ID out of PR title; note if branch name still links Linear.

## Under Sindri (`AW_RESULT_SKILL=bugFixOrchestrator`)

- **Prefix:** `PREFIX="${AW_SINDRI_BRANCH%/work}"`. Working branch `$PREFIX/fix`, candidates `$PREFIX/a<attempt>` (`-h<n>` in mode B). Never `bugfix/<ticket-slug>`.
- **Single worktree:** create candidates sequentially via `git checkout -b $PREFIX/a<attempt> <baseline-commit>` (no `git worktree add`, skip worktree removals).
- **Push & draft PR:** for `resolved`/`partial`, run duplicate gate first, push `git push origin <winning>:refs/heads/$AW_SINDRI_BRANCH`, build `<body.md>` from `_shared/pr-body.md` (validate with `node scripts/ci/check-pr-description.mjs --body-file <body.md>` if present), open draft PR (`gh pr create --draft --body-file <body.md>`), record `pr` URL, then `git checkout --detach`. For `unresolved`, open no PR and omit `pr`.
- **Skip Linear comment & `shipRelease`/`prChampion`** (Sindri workflow owns review/address/ready).
- **Questions & blocked stack preflight → `"waiting"`** (never `AskUserQuestion`); dirty tree stops as `unresolved`.
