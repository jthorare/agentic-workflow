---
description: Hook handlers — protocol, fail-open logging, the send queue, adding a hook
globs:
  - "config/hooks/**"
  - "config/lib/**"
  - "config/settings.json"
  - "src/Hooks/**"
paths:
  - "config/hooks/**"
  - "config/lib/**"
  - "config/settings.json"
  - "src/Hooks/**"
alwaysApply: false
---

# Hook Protocol Rules

A hook is a handler in `aw-hook` (`src/Hooks/Aw.Hooks.Features/Protocol/Pipeline`). Which event it runs on, and how it is installed: `.agents/rules/hooks-adapters.md`.

## Protocol

- The program reads the agent's JSON from stdin. `PreToolUse` carries `tool_name` and `tool_input`.
- Claude Code and Codex: exit 0 allows, exit 2 denies with the reason on stderr. An allow prints nothing, never a blanket `allow`.
- Cursor and Antigravity: always exit 0 with a JSON decision.
- SessionStart: what a handler prints is added to the session. The exit code is ignored.

## PreToolUse handlers on shell commands

| Handler | Blocks | Suggestion |
|------|--------|------------|
| `block-destructive` | `rm -rf`, `git reset --hard`, `git push --force` (not `--force-with-lease`), `git checkout .`, `git clean -f` | Use safer alternatives (trash, stash, etc.) |
| `block-push-main` | `git push` to main/master (explicit ref, or implicit via the branch of the repo the push runs in: `git -C <dir>`, a `cd <dir>` before it, the payload's `.cwd`, then the hook's directory) | Create a feature branch and open a PR |
| `block-worktree-add` | `git worktree add`, and on Claude Code `EnterWorktree` without `path` and `Agent` with `isolation: "worktree"` | The one worktree rule (`config/worktree-rule.md`, the `aw:worktree` block): `sindri worktree create <branch> --json` (MCP `worktree_create`; `--base <ref>` for a tree at a commit, a branch or a PR head) in a Sindri-profiled repo, where every `git worktree add` is denied, with or without a start point; `clove new <branch> --json` in a clove repo that isn't profiled, or in any clove repo with `AW_SINDRI_DISABLE=1` |
| `detect-secrets` | AWS keys (`AKIA...`), GitHub tokens (`ghp_/gho_/ghs_`), Bearer tokens in curl, secret env var assignments (>20 chars) | Use `.env` files, secrets manager, or `gh auth login` |
| `rtk-rewrite` | Nothing: it rewrites eligible commands to `rtk <command>`. It runs after the guards, so they see the original command | — |

`git-context` prints the branch, the last 5 commits, the working tree status, one line that points at the repo's command catalog, and in a checkout with `docs/teams/handoff.md` the path and age of each team's handoff note, never its text.

## Adding a hook

1. Write the failing test in `tests/Aw.Hooks.Tests`.
2. Add the handler method on `HookCall` and its `add(…)` line in `HookPipeline.cs`. Return `Deny` with the reason, or `Allow`. Never let a payload reach a log.
3. Add its row to `HookPacks.cs`: the pack and the events per agent. `RegistrationCoverageTests` fails when a registered event never reaches the handler, or a handler has no row.
4. Add its row to `HookInventory.Scripts`, and a new state path to `HookInventory.StatePaths` (sandbox spec §3.1). `HookInventoryTests` checks both.
5. Document it here or in `hooks-adapters.md`, and in `docs/csharp/hooks.md`.

Pass payload-sized text to a child process on stdin, never as an argument: Linux caps one argument at 128 KiB (#4300, #4308).

## Fail-open logging (HOOK-FAILOPEN)

A handler **fails open** when its own error turns into an allow: judge missing or erroring, a payload it can't read, unreadable state. Each such path names a cause, and the program appends one line to `${AW_STATE_DIR:-~/.agentic-workflow}/logs/failopen.log`:

```json
{"ts":"2026-10-10T06:30:00Z","event":"HOOK-FAILOPEN","hook":"send-gate","cause":"judge-exit-127","provider":"claude"}
```

- **Logging only.** Nothing the logger hits can change the exit code, stdout or stderr. Payload text never reaches the log. It writes only to a regular file (mode 0600), never through a link or to a FIFO, and rotates to `failopen.log.1` past `AW_FAILOPEN_MAX_BYTES` (default 1 MiB).
- `config/hooks/tests/failopen.test.sh` runs every documented cause against the program and against the baseline in `config/hooks/tests/fixtures/failopen-baseline/`. If you change a decision on purpose, refresh its baseline in the same PR.
- Fail-open hooks and their causes:
  - `send-gate`: `locks-lib-missing`, `outbox-lock-timeout`, `outbox-unreadable`, `outbox-unwritable`, `outbox-broken-line`, `judge-exit-<N>`, `judge-output-unparsable`, `judge-decision-missing`, `host-term`
  - `scope-gate`: the judge causes plus `judge-decision-unknown` and `host-term`
  - `trait-check`: `judge-missing`, `jev-unavailable`, `judge-exit-<N>`, `mktemp`, plus the input causes
  - `external-write-guard`: `session-id-missing`, `session-state-unreadable`, `host-term`
  - `done-gate`: `transcript-unreadable`, `no-assistant-line`, `transcript-line-unparsable`, `judge-ask-check-exit-<N>`, `judge-brief-exit-<N>` (but not "no brief for …"), `timeout` (the hook outlived `AW_DONE_GATE_BUDGET_MS`, default 10000; it exits 0 and prints nothing), `host-term`
  - `outbox-flush`: `locks-lib-missing`, `outbox-lock-timeout`, `outbox-unreadable`, `outbox-unwritable`, `outbox-broken-line`, `host-term`
  - `prompt-sort`, `sindri-nudge`, `sindri-tasks`: `timeout` (the hook or its CLI outlived its budget and the hook printed nothing)
  - `judge-health`, `sindri-nudge`, `sindri-tasks`: `budget-skip` (the hook is over its budget in this session with `enforce` set to `skip`, so it did not run; `docs/hooks/hook-costs.md` "Budget skip")
  - `meta-stop-gate`: `meta-exit-<N>` (aw-meta erroring; exit 1 is its block, not a failure)
  - `meta-outbox`: `meta-exit-<N>`
  - `meta-lane-gate`: `lane-inbox-exit-<N>`, `lane-reply-exit-<N>`, `lane-stop-check-exit-<N>` (exit 1 is its block, not a failure), each followed by `-AW-META-NNN` when aw-meta printed a coded error (the code only, never its text), and `lane-name-invalid`
  - `session-id-report`: `field-missing`, `id-invalid`, `lane-name-invalid`, `launch-id-invalid`, `write-failed`
  - the three Bash safety hooks: the input causes only

  Every hook in that list also logs the input causes.
- A handler the host ends with `TERM` logs `host-term`. `KILL` can't be logged.
- Advisory handlers with no allow or deny (context-guard, done-gate-annotate, rtk-rewrite, git-context) don't log. Neither do handlers that fail closed (turn-origin; send-gate's unknown decision, which queues and denies).
- Read the log as untrusted input. It is observability, not a release gate.

## The contract suites

`AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh [--list | suite...]` runs the bash suites that pin what each handler answers. CI runs them in the .NET job (step: Hook contract), because the bash job has no .NET SDK. `bash src/Hooks/aot-smoke/run.sh` builds the program to `artifacts/aot-hooks-smoke/bin/aw-hook`.

## The send queue (`send-gate`, `outbox-flush`)

Claude Code only (pack `judge`). `send-gate` (PreToolUse `SendMessage`) asks `judge wake-gate` and queues a held-back message in `judge/outbox/<session id>.jsonl`. `outbox-flush` runs on `Stop` (the lead) and `TeammateIdle` (a teammate) (#6139).

- **A hook can't send a message.** It can only hold the sender for one more round (exit 2, stderr lists recipients and texts). It marks the listed items `held`. A held item never holds again, so there is no loop.
- **Never judged, so never queued:** `ACTION`, `BLOCKING`, `BLOCKER`, `VERDICT`, `verdict`, `blocking`, `changes requested`, `review: OK at <sha>` or `blocked at <sha>`, a question, a sentence that starts with `stop`, `do not` or `don't`. Also: the same text a second time, and any send to a recipient with a `held` item.
- **Attached text names its sender** and travels only with a send of that sender to that recipient. The main session has a null `agentType`. Unnamed subagents of one type differ by `agentId`. Nothing runs for an unnamed subagent when it ends, and the refusal says so.
- **Nothing is lost on a bad queue**. A line that is not a JSON object moves to `<session id>.jsonl.bad`. When the hook can't write the queue, it lets the message through.
- **The refusal text must be true** for its sender. Change it with the events the installer registers.
- Tests: `config/lib/tests/{send-gate,outbox-flush}.test.sh`.

## Limits removed in q93 (lane and meta hooks)

- `external-write-guard` never denies in a meta-harness lane or the meta itself (`AW_META_TEAM` and `AW_META_LANE` both set): they work unattended and never get a human turn to clear `auto_continued_at`. Interactive sessions keep the block.
- `send-gate`: in a lane or the meta (`AW_META_LANE` set), a message to `main`, `team-lead` or the team's `metaLane` skips wake gating. Queued items no longer expire (the 2 h expiry and `expired.jsonl` are gone).
- `outbox-flush`: a queued item with a null `agentType` is the lead's own and matches the lead (no `teammate_name`) only, never a teammate.
- `done-gate`: a done claim needs some evidence (URL, `npm`/`pytest`/`vitest`, `PR #n`, `dotnet`/`cargo`/`go` test or build output, "N passed"), without a brief; with a brief it passes. The acceptance-criteria prefix match is gone. It ends itself after `AW_DONE_GATE_BUDGET_MS` of wall-clock time (default 10000), kills the judge under it, logs `timeout` and exits 0; host timeout 25 s. It never auto-continues a session whose Stop input lists `background_tasks`: that session only waits (#6550).

## Details in docs/hooks/

Read the page before you change the hook it describes.

| Topic | Rule to keep | Page |
|---|---|---|
| Images for the judge (`done-gate`, `scope-gate`, `send-gate`, `prompt-sort`) | At most 4 files and 4 MiB, only files really under the checkout. A call without images sends the same input as before | `docs/hooks/judge-images.md` |
| Time budgets (`done-gate`, `prompt-sort`, `sindri-nudge`, `sindri-tasks`) | The child and everything under it ends at the budget, and the cause is `timeout` | `docs/hooks/watchdogs.md` |
| Trait check (`trait-check`, opt-in) | One rule per file in `.agents/traits/`. `setup.sh` never installs it | `docs/hooks/trait-check.md` |
| A repo's exception to `external-write-guard` | `.agentic-workflow/hooks.json` counts only as it stands on the repo's default branch, last fetched. `--admin`, `--auto` and `--disable-auto` stay refused | `docs/hooks/external-write-guard.md` |
| Cost records | Never put a handler that can deny on the advisory list | `docs/hooks/hook-costs.md` |
