---
description: Hook scripts — protocol, fail-open logging, the send queue, adding a hook
globs:
  - "config/hooks/*.sh"
  - "config/lib/**"
  - "config/settings.json"
paths:
  - "config/hooks/*.sh"
  - "config/lib/**"
  - "config/settings.json"
alwaysApply: false
---

# Hook Protocol Rules

Write hook logic once in `config/hooks/*.sh` against the Claude Code protocol. Installers, per-provider adapters and the hook inventory: `.agents/rules/hooks-adapters.md`.

## Hook Protocols

**PreToolUse protocol:**
- Scripts read JSON from stdin: `{"tool_name": "...", "tool_input": {...}}`
- Exit 0 = allow the tool call to proceed
- Exit 2 = deny with the reason on stderr (Claude Code shows only stderr on a deny; the Codex and Cursor adapters join stdout and stderr)

**SessionStart protocol:**
- No stdin input — scripts receive no data from the host (adapters discard any provider payload)
- Output context or information to stdout (the host injects it at session start)
- Exit code is ignored

## PreToolUse Hooks (matcher: `Bash`; Cursor: `beforeShellExecution`)

| Hook | Blocks | Suggestion |
|------|--------|------------|
| `block-destructive.sh` | `rm -rf`, `git reset --hard`, `git push --force` (not `--force-with-lease`), `git checkout .`, `git clean -f` | Use safer alternatives (trash, stash, etc.) |
| `block-push-main.sh` | `git push` to main/master (explicit ref, or implicit via the branch of the repo the push runs in: `git -C <dir>`, a `cd <dir>` before it, the payload's `.cwd`, then the hook's directory) | Create a feature branch and open a PR |
| `block-worktree-add.sh` | `git worktree add` inside a repo `clove repos` lists (when `clove` is on PATH) | The one worktree rule (`config/worktree-rule.md`, the `aw:worktree` block): `sindri worktree create <branch> --json` (MCP `worktree_create`; `--base <ref>` for a tree at a commit, a branch or a PR head) in a Sindri-profiled repo, where every `git worktree add` is denied, with or without a start point; `clove new <branch> --json` in a clove repo that isn't profiled, or in any clove repo with `AW_SINDRI_DISABLE=1` |
| `detect-secrets.sh` | AWS keys (`AKIA...`), GitHub tokens (`ghp_/gho_/ghs_`), Bearer tokens in curl, secret env var assignments (>20 chars) | Use `.env` files, secrets manager, or `gh auth login` |
| `rtk-rewrite.sh` | Rewrites eligible commands (`git`, `vitest`, `npm test`, `tsc`, `eslint`, `cargo`, `next build`) to `rtk <command>` for token compression | — |

`rtk-rewrite.sh` runs last in the Bash chain — after the safety hooks — so safety checks always see the original unmodified command.

## SessionStart Hooks

| Hook | Outputs |
|------|---------|
| `git-context.sh` | Current branch, last 5 commits, working tree status, and one `Commands: N in .agentic-workflow/commands.json; find one with: aw-commands search <words>` line when the repo has a command catalog (#4221; nothing without jq or for a file that isn't JSON). In a checkout with `docs/teams/handoff.md`, also the path and age of each team's handoff note (`teams/<linux\|mac\|work>/handoff.md` under the state dir), never its text; `context-guard.sh` then names it to the lead (#6077). |
| `sindri-nudge.sh` | One line when the session's repo is not in the approved sindri profile; silent otherwise; bounded by `AW_SINDRI_NUDGE_BUDGET_MS` |

`providers/claude/install-hooks.sh` also removes the SessionStart entry and `~/.claude/hooks/` copy of the retired `bridge-context.sh` hook left by older installs.

## Adding a New Hook

The steps below apply to **PreToolUse hooks**. SessionStart hooks have different behavior: they receive no stdin, write informational output to stdout, and their exit code is ignored.

**PreToolUse hook steps:**

1. Create the script in `config/hooks/<name>.sh` — make it executable (`chmod +x`)
2. Read JSON from stdin: `input=$(cat)` then parse with `jq`
3. Exit 0 to allow the action, exit 2 to block with the reason on stderr
4. Register it in each `providers/<name>/install-hooks.sh` (or a `scripts/install-*.sh --provider` lever installer) via `aw_hook_set`; skip providers whose hook system lacks the event and record it in the `config/hooks/adapters/README.md` mapping table
5. Document it in this file (protocol, fail-open causes) or in `hooks-adapters.md` (its row in "Hook Files"), and in the `config/` line of `docs/reference/repo-map.md`

**Never put payload-sized text on argv** (#4300, #4308). Linux caps one argument (and one env string) at 128 KiB. Past it, exec fails, the
hook gets empty output and fails open: a padded `rm -rf` passed the Cursor adapter, and a long message skipped send-gate. Pipe the
payload to `jq` on stdin and pass other big strings as `--rawfile name <(printf '%s' "$VAR")` (or `--slurpfile` for JSON). Keep `--arg`
/ `--argjson` for short values: ids, event names, paths, fixed reasons. Shell functions and builtins (`printf`, `echo`) are fine; the limit
is on exec. A hook test for a new input path adds a 200 KB row. Short text a hook builds itself is exempt: `done-gate-annotate.sh`
(fixed text plus the brief quote cut to 120 characters), `context-guard.sh`'s and `retry-gate.sh`'s `--arg m "$MSG"`.

A PR that adds or renames a `config/hooks/*.sh` script, or makes a hook or a lib it sources use a new `$AW_STATE_DIR` path, runs `bash config/hooks/tests/hook-inventory.test.sh`: the script needs a row in `HookInventory.Scripts` and the path a row in `HookInventory.StatePaths` (sandbox spec §3.1).

## Fail-open logging (HOOK-FAILOPEN)

A hook **fails open** when its own error turns into an allow or a let-through: judge missing or erroring, a payload it can't read, unreadable state. Each such path calls `failopen <cause>` right before it allows, which appends one line to `${AW_STATE_DIR:-~/.agentic-workflow}/logs/failopen.log`:

```json
{"ts":"2026-10-10T06:30:00Z","event":"HOOK-FAILOPEN","hook":"send-gate","cause":"judge-exit-127","provider":"claude"}
```

- The logger is `config/lib/failopen.sh` (`aw_failopen <hook> <cause>`). `aw_failopen <hook> input "$INPUT" '<jq predicate>'` classifies a payload the hook couldn't use: `empty-input`, `jq-missing`, `input-unparsable`, or `field-missing` when the predicate holds (the payload names the hook's own tool but lacks the field it checks). It logs nothing for any other readable payload. Installers copy it to `<hooks-dir>/lib/failopen.sh`; a hook looks there first, then at `../lib/` (a repo checkout).
- **Logging only.** Each hook's `failopen()` wrapper (and the adapters' `aw_adapter_failopen`) runs the logger in a subshell with `set +eu`, its output discarded and `|| true`. Nothing the logger hits (HOME unset, `date` missing, an unwritable dir) can change the hook's exit code, stdout or stderr. With neither `AW_STATE_DIR` nor `HOME` set, it logs nothing. Payload content never reaches the log. The logger writes only to a regular file, or creates one, with mode `0600`. A symlink, FIFO or device at the log path is never opened, because opening a FIFO would block the hook into its host timeout. The log rotates to `failopen.log.1` past `AW_FAILOPEN_MAX_BYTES` (default 1 MiB). Only one writer rotates at a time (an mkdir lock, re-checking the size under it), and a non-regular `.1` is never replaced. An adapter that already logged the host payload exports `AW_FAILOPEN_INPUT_LOGGED=1`, so the hook behind it doesn't count the same payload again as `field-missing`.
- `config/hooks/tests/failopen.test.sh` runs every documented cause against the current hook and against the baseline copy in `config/hooks/tests/fixtures/failopen-baseline/` (the hooks before logging was added). It requires identical stdout, stderr and exit code under a 10 s watchdog. The `jq-missing` rows have no baseline run, because the old copies print `jq: command not found`: the hook must allow, keep stderr empty and log one row (`done-gate-annotate` and `subagent-start-map` have no logger and log none). It also runs every fail-open hook and both adapters with HOME unset, with `date` missing and with a FIFO log. If you change a hook's decision on purpose, refresh its baseline copy in the same PR.
- Fail-open hooks and their causes:
  - `send-gate`: `locks-lib-missing`, `outbox-lock-timeout`, `outbox-unreadable`, `outbox-unwritable`, `outbox-broken-line`, `judge-exit-<N>`, `judge-output-unparsable`, `judge-decision-missing`, `host-term`
  - `scope-gate`: the judge causes plus `judge-decision-unknown` and `host-term`
  - `trait-check`: `judge-missing`, `jev-unavailable`, `judge-exit-<N>`, `mktemp`, plus the input causes
  - `external-write-guard`: `session-id-missing`, `session-state-unreadable`, `host-term`
  - `done-gate`: `transcript-unreadable`, `no-assistant-line`, `transcript-line-unparsable`, `judge-ask-check-exit-<N>`, `judge-brief-exit-<N>` (but not "no brief for …"), `timeout` (the hook outlived `AW_DONE_GATE_BUDGET_MS`, default 10000; it exits 0 and prints nothing), `host-term`
  - `outbox-flush`: `locks-lib-missing`, `outbox-lock-timeout`, `outbox-unreadable`, `outbox-unwritable`, `outbox-broken-line`, `host-term`
  - `prompt-sort`, `sindri-nudge`, `sindri-tasks`: `timeout` (the hook or its CLI outlived its budget and the hook printed nothing)
  - `judge-health`, `sindri-nudge`, `sindri-tasks`: `budget-skip` (logged by `config/lib/hook-cost.sh`, not the hook: the hook is over its budget in this session with `enforce` set to `skip`, so the wrapper or the adapter did not run it; `docs/hooks/hook-costs.md` "Budget skip")
  - `meta-stop-gate`: `meta-exit-<N>` (aw-meta erroring; exit 1 is its block, not a failure)
  - `meta-outbox`: `meta-exit-<N>`
  - `meta-lane-gate`: `lane-inbox-exit-<N>`, `lane-reply-exit-<N>`, `lane-stop-check-exit-<N>` (exit 1 is its block, not a failure), each followed by `-AW-META-NNN` when aw-meta printed a coded error (the code only, never its text), and `lane-name-invalid`
  - `session-id-report`: `field-missing`, `id-invalid`, `lane-name-invalid`, `launch-id-invalid`, `write-failed`
  - the three Bash safety hooks: the input causes only
  - the Codex/Cursor adapters (`<provider>-adapter`): the input causes, `args-invalid`, `payload-unparsable`, `hook-script-missing`, `hook-exit-<N>`, and `result-unparsable` (Cursor only)

  Every hook in that list also logs the input causes.
- **Crashes are not counted under Claude Code (known gap).** No fail-open hook has an `EXIT` trap. On bash 3.2 a trap turns a `set -u` or `${x:?}` abort under `set -e` into exit 0, which is a decision change. A hook that crashes (exit other than 0 or 2) keeps its exit code, and Claude Code treats it as a non-blocking error. Under Codex/Cursor the adapter logs `hook-exit-<N>`. The test pins the crash exit codes and checks that a group `TERM` during a slow judge exits as fast as the baseline.
- **Counted under Claude Code: a hook killed by the host's timeout.** `send-gate`, `scope-gate`, `external-write-guard`, `outbox-flush` and `done-gate` log cause `host-term` on `TERM`. At a timeout Claude Code sends `TERM` to the whole process group of its `sh -c` (measured on 2.1.333), then `KILL` about 1.4 s later, so a slow `judge` gets the signal directly and dies at once. The four plain hooks run `trap 'failopen host-term; trap - TERM; kill -TERM $$' TERM`: log, reset the trap, re-raise, so the exit status stays 143 and nothing prints. `done-gate` logs from its watchdog wrapper's existing `TERM` trap, which still exits 0. A `TERM` sent to the hook's pid alone still waits for the running foreground command, because bash defers a trapped signal; the host doesn't send that, and `failopen.test.sh` pins both. Under Codex and Cursor the adapter counts the exit as before. `KILL` runs no trap and is not counted. Never add an `EXIT` trap.
- **Not counted (known limit):** an event written while `date` is missing from PATH has an empty `ts`. The line is still written, but a reader can't place it in a time window. `date` is a POSIX base utility in `/bin`, and bash 3.2 (macOS) has no builtin clock to fall back on.
- Advisory hooks with no allow/deny (context-guard, done-gate-annotate, rtk-rewrite, the other SessionStart hooks) don't log; prompt-sort, sindri-nudge and sindri-tasks log only their budget timeout. Neither do hooks that fail closed (turn-origin; send-gate's unknown decision, which queues and denies).
- Read `failopen.log.1` and `failopen.log` as untrusted input. The log is general observability: it shows when and why a hook let something through on its own error. It is not a release or cutover gate.
- A new hook with a fail-open path must call `failopen` with a fixed cause word on it.

## The send queue (`send-gate.sh`, `outbox-flush.sh`)

Installed by `scripts/install-wake-gating.sh`, Claude Code only. `send-gate.sh` (PreToolUse `SendMessage`) asks `judge wake-gate` and queues a held-back message in `judge/outbox/<session id>.jsonl`. `outbox-flush.sh` runs on `Stop` (the lead) and `TeammateIdle` (a teammate) (#6139).

- **A hook can't send a message.** It can only hold the sender for one more round (exit 2, stderr lists recipients and texts). It marks the listed items `held`. A held item never holds again, so there is no loop.
- **Never judged, so never queued:** `ACTION`, `BLOCKING`, `BLOCKER`, `VERDICT`, `verdict`, `blocking`, `changes requested`, `review: OK at <sha>` or `blocked at <sha>`, a question, a sentence that starts with `stop`, `do not` or `don't`. Also: the same text a second time, and any send to a recipient with a `held` item.
- **Attached text names its sender** and travels only with a send of that sender to that recipient. The main session has a null `agentType`. Unnamed subagents of one type differ by `agentId`. Nothing runs for an unnamed subagent when it ends, and the refusal says so.
- **Nothing is lost on a bad queue** (`config/lib/outbox.sh`). A line that is not a JSON object moves to `<session id>.jsonl.bad`. When the hook can't write the queue, it lets the message through.
- **The refusal text must be true** for its sender. Change it with the events the installer registers.
- Tests: `config/lib/tests/{send-gate,outbox-flush,install-wake-gating}.test.sh`.

## Limits removed in q93 (lane and meta hooks)

- `external-write-guard.sh` never denies in a meta-harness lane or the meta itself (`AW_META_TEAM` and `AW_META_LANE` both set): they work unattended and never get a human turn to clear `auto_continued_at`. Interactive sessions keep the block.
- `send-gate.sh`: in a lane or the meta (`AW_META_LANE` set), a message to `main`, `team-lead` or the team's `metaLane` skips wake gating. Queued items no longer expire (the 2 h expiry and `expired.jsonl` are gone).
- `outbox-flush.sh`: a queued item with a null `agentType` is the lead's own and matches the lead (no `teammate_name`) only, never a teammate.
- `done-gate.sh`: a done claim needs some evidence (URL, `npm`/`pytest`/`vitest`, `PR #n`, `dotnet`/`cargo`/`go` test or build output, "N passed"), without a brief; with a brief it passes. The acceptance-criteria prefix match is gone. It ends itself after `AW_DONE_GATE_BUDGET_MS` of wall-clock time (default 10000), kills the judge under it, logs `timeout` and exits 0; host timeout 25 s. It never auto-continues a session whose Stop input lists `background_tasks`: that session only waits (#6550).

## Details in docs/hooks/

Read the page before you change the hook it describes.

| Topic | Rule to keep | Page |
|---|---|---|
| Images for the judge (`done-gate`, `scope-gate`, `send-gate`, `prompt-sort`) | At most 4 files and 4 MiB, only files really under the checkout. A call without images sends the same input as before | `docs/hooks/judge-images.md` |
| Watchdogs (`done-gate`, `prompt-sort`, `sindri-tasks`) | Kill by pid through `config/lib/kill-tree.sh`, log `timeout` at the kill, end the watchdog with `KILL`, never `TERM`. Change the lib and the fallback line of all three hooks together | `docs/hooks/watchdogs.md` |
| Trait check (`trait-check.sh`, opt-in) | One rule per file in `.agents/traits/`. `setup.sh` never installs it | `docs/hooks/trait-check.md` |
| A repo's exception to `external-write-guard.sh` | `.agentic-workflow/hooks.json` counts only as it stands on the repo's default branch, last fetched. `--admin`, `--auto` and `--disable-auto` stay refused | `docs/hooks/external-write-guard.md` |
| Cost records | Build a Claude command with `aw_claude_hook_cmd`. Never wrap the Bash safety group | `docs/hooks/hook-costs.md` |
