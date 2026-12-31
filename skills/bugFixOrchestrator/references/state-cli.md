# Bug Fix Orchestrator Reference: State CLI, Locks & Recovery

Loaded on demand when resuming, recovering a frozen environment, resolving lock waits/refusals, or reading `repo.json`.

## Frozen Environment Recovery (`AW-BUGFIX-014`)

When a resumed session has a changed `PATH` or `HOME`, `record-run` refuses with `AW-BUGFIX-014` naming the changed variables (tell the user variable names only, never values). Restore old values first; if impossible, recover cleanly without editing `state.json`:

1. Create clean checkouts of `baseline.commit` and the candidate commit (from `bugfix-state status`), with dependencies installed if needed.
2. Run:
   ```bash
   locked bugfix-state recover --state "$STATE-recovered" --from "$STATE" --candidate <id> --baseline-cwd <red-checkout> --cwd <candidate-checkout>
   ```
3. Switch `STATE` to `$STATE-recovered` (copy `sweep.md` and `red-base` if present) and run `bugfix-state judge <id>`. Any refusal (`AW-BUGFIX-026`, etc.) is final.

## Locking & Exit Codes

Every test run, `ui-evidence` run, or dependency install runs via `locked <cmd…>` (holds QA-stack lock + one `AW_HEAVY_SLOTS` slot; waits up to `AW_QA_WAIT_SECONDS`, default 5400s — start in background and wait):
- Never start a duplicate copy (exit 73), never delete/move locks, never redirect `AW_QA_STACK_LOCK` / `AW_HEAVY_JOB_LOCK`.
- Exit 73: duplicate already queued (did not run). Exit 75: wait deadline exceeded (report blocked on lock). Exit 129/130/143: cancelled. Any other exit is the command's own.
- **Refusals to expect:** dirty tree or untracked files on `run-test`/`run-ui`/`record-candidate`/`record-run`; non-test-runner commands or modified frozen env (`AW_BUGFIX_CHECK_ENV`); busy state lock (`AW_BUGFIX_LOCK_WAIT_SECONDS`); `DOTNET_SYSTEM_IO_DISABLEFILELOCKING` set (unset it). Checks time out after 30 min (`AW_BUGFIX_CHECK_TIMEOUT_SECONDS`, SIGTERM + 30s grace `AW_BUGFIX_CHECK_GRACE_SECONDS`).

## Per-Repo Config (`repo.json`)

Read optional `<repo>/.agentic-workflow/repo.json` via `bash "$SHARED_DIR/repo-config.sh" get repo <key> --json` (`variants`, `siblingSurfaces`, `dataRepair`, `environments`, `tickets`):
- Missing script, exit 3 (no file), or exit 4 (no key) → skip gracefully.
- Exit 5 (schema-invalid) → skip and note in `resolution.md`; never stop the fix.
- Exit 2 (usage) → fix the command.
