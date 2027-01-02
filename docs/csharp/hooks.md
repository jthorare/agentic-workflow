# `aw-hook` (Tier-3 NativeAOT Hook Runtime)

`aw-hook` (`src/Hooks/Aw.Hooks.{Core,Features,Infrastructure,Host}`) is the Tier-3 NativeAOT C# hook runtime that unifies the four host provider protocols (Claude Code, Codex CLI, Cursor Agent, and Antigravity CLI) inside a single sub-15 ms native binary with zero `jq` subprocesses.

## Package shape and dependencies

- **Tier:** 3 (`AwHooks` in `deps.yaml`).
- **Project references:** `Aw.Kernel`, `Aw.Kernel.Telemetry`, and `Aw.Redaction` (Tier 0 only — keeps `e_sqlite3` and `SkiaSharp` out of the hook hot path).
- **CLI edges:** `Judge`, `Meta`, `Sindri` via `IProcessRunner` (`UseShellExecute = false`, `ArgumentList`, `--` separator, stdin piping for `>128 KiB` payloads; enforced by `ARCH-HOOK-PROC-001`).
- **File edges:** `Judge` (`judge/sessions`, `judge/outbox`, `judge/teammate-names.jsonl`) and `Sindri` (`fleet`).
- **Packaging:** `scripts/install-cs.sh` NativeAOT-publishes `aw-hook` and links `~/.local/bin/aw-hook -> $AW_STATE_DIR/bin/cs/current/aw-hook` directly via `link_through_current` (no bash wrapper).

## CLI grammar

```text
aw-hook <event> --provider <claude|codex|cursor|antigravity> [--sandbox] [--only <csv>] [--exclude <csv>] [--raw]
aw-hook dispatch --provider <p> [--event <e>] [--raw] [--only <csv>]   # takes the event from the payload
aw-hook install --provider <p>[,<p>...] [--packs <csv>] [--target-dir <dir>] [--dry-run] [--uninstall]
aw-hook help | --help
aw-hook version | --version
```

### Supported host events

`pre-tool-use`, `post-tool-use`, `post-tool-use-failure`, `stop`, `session-start`, `session-end`, `user-prompt-submit`, `subagent-start`, `subagent-stop`, `permission-request`, `notification`, `teammate-idle`, `after-agent-response`, `before-mcp-execution`, `pre-invocation`.

### Exit codes

- `0`: Allow, JSON response written (or empty stdout on Claude neutral allow / fail-open). Cursor and Antigravity always exit `0` with valid JSON decisions.
- `2`: Deny / block on Claude Code and Codex (deny reason on stderr, empty stdout); or CLI usage / unknown provider/event error (`AW-HOOK-001` / `AW-HOOK-002`).
- `1`: Reserved for non-hook command failures.

### Flags and environment

- `--sandbox` or `AW_SANDBOX=1`: Drops the four sandbox-exempt handlers (`external-write-guard`, `record-teammate-name`, `scope-gate`, `send-gate`).
- `--exclude <csv>`: Excludes additional handler names.
- `--raw`: Passes raw host stdin through unchanged (probe logging).
- `--only <csv>`: Runs only the named handlers. Every installed entry names its handlers this way.
- `aw-hook exec` and `AW_HOOK_LEGACY` are retired. The verb is a usage error (exit 2) and the variable fails with `AW-HOOK-012`, because there is no bash hook to fall back to.

## Install

`aw-hook install` writes one entry per event into the agent's own hook file. The entry names the handlers of the chosen packs:

```text
'<state>/bin/cs/current/aw-hook' pre-tool-use --provider codex --only block-destructive,detect-secrets # aw:native
```

- Without `--packs` it installs `safety`, `worktree`, `secrets`, `retry`, `fleet`, `judge` and `sindri`. `scope-gate`, `trait-check`, `meta` and `probe` are opt-in, and an opt-in pack that is already there stays.
- It replaces every entry of the older bash install in place, and leaves other hooks alone. A second run changes nothing.
- `--uninstall` removes the named packs, or everything of ours without `--packs`.
- `--target-dir` is one agent's separate home (`settings.json` or `hooks.json` in it). Nothing outside it is written.
- Codex runs a new or changed command only after you trust it: run `/hooks` in `codex`. The installer prints that when it changed a command. `sindri doctor` reports the state as `codex-hooks-trust`.
- Exit 0: done. Exit 1: at least one agent failed, the others are done (`AW-HOOK-010`, `AW-HOOK-011`). Exit 2: usage.

### Event mapping

Written from `src/Hooks/Aw.Hooks.Features/Install/HookPacks.cs`, the one source. A dash means the agent has no such event or the handler makes no sense there.

| Pack | Handler | Claude Code | Codex | Cursor | Antigravity |
|---|---|---|---|---|---|
| safety | `block-destructive` | PreToolUse | PreToolUse | beforeShellExecution | PreToolUse |
| safety | `block-push-main` | PreToolUse | PreToolUse | beforeShellExecution | PreToolUse |
| safety | `rtk-rewrite` | PreToolUse | PreToolUse | preToolUse | PreToolUse |
| safety | `heavy-nudge` | PreToolUse | PreToolUse | preToolUse | — |
| safety | `git-context` | SessionStart | SessionStart | sessionStart | SessionStart |
| safety | `retention` | SessionStart | SessionStart | sessionStart | SessionStart |
| safety | `winch` | PreToolUse, Stop | — | — | — |
| safety | `bash-permission` | PermissionRequest | — | — | — |
| safety | `evolution-agy` | — | — | — | PostToolUse |
| worktree | `block-worktree-add` | PreToolUse | PreToolUse | beforeShellExecution | PreToolUse |
| secrets | `detect-secrets` | PreToolUse | PreToolUse | beforeShellExecution | PreToolUse |
| retry | `retry-gate` | PreToolUse | PreToolUse | preToolUse | — |
| retry | `retry-record` | PostToolUseFailure, PostToolUse | PostToolUse | postToolUseFailure, postToolUse | — |
| retry | `dup-script-gate` | PreToolUse | PreToolUse | preToolUse | — |
| fleet | `fleet-state` | SessionStart, UserPromptSubmit, PermissionRequest, Notification, PreToolUse, PostToolUse, Stop, SessionEnd | SessionStart, UserPromptSubmit, PermissionRequest, PostToolUse, Stop | sessionStart, beforeSubmitPrompt, postToolUse, stop, sessionEnd | SessionStart, PreInvocation, PostToolUse, Stop |
| judge | `judge-health` | SessionStart | SessionStart | sessionStart | SessionStart |
| judge | `prompt-sort` | UserPromptSubmit | UserPromptSubmit | — | — |
| judge | `done-gate` | Stop | Stop | stop | Stop |
| judge | `done-gate-annotate` | PostToolUse | — | — | — |
| judge | `external-write-guard` | PreToolUse | PreToolUse | beforeShellExecution, beforeMCPExecution | PreToolUse |
| judge | `turn-origin` | UserPromptSubmit | UserPromptSubmit | beforeSubmitPrompt | PreInvocation |
| judge | `context-guard` | PostToolUse | PostToolUse | — | — |
| judge | `send-gate` | PreToolUse | — | — | — |
| judge | `record-teammate-name` | PreToolUse | — | — | — |
| judge | `outbox-flush` | Stop, TeammateIdle | — | — | — |
| sindri | `sindri-nudge` | SessionStart | SessionStart | sessionStart | SessionStart |
| sindri | `sindri-tasks` | UserPromptSubmit | UserPromptSubmit | — | — |
| scope-gate | `scope-gate` | PreToolUse | PreToolUse | subagentStart | — |
| scope-gate | `subagent-start-map` | SubagentStart | SubagentStart | — | — |
| trait-check | `trait-check` | PostToolUse, Stop | PostToolUse, Stop | postToolUse, stop | — |
| meta | `meta-stop-gate` | Stop | — | — | — |
| meta | `meta-outbox` | PostToolUse | — | — | — |
| meta | `meta-board-line` | UserPromptSubmit, PostToolUse | — | — | — |
| meta | `session-id-report` | — | SessionStart | sessionStart | — |
| meta | `meta-lane-gate` | — | UserPromptSubmit, Stop | sessionStart, postToolUse, afterAgentResponse, stop | — |
| probe | `probe-log` | UserPromptSubmit, Stop, SubagentStop, TeammateIdle, SubagentStart, PermissionRequest, Notification, SessionStart, SessionEnd, PreToolUse, PostToolUse | UserPromptSubmit, Stop, SubagentStop, SubagentStart, PreToolUse, PostToolUse | beforeSubmitPrompt, stop, subagentStop, subagentStart, preToolUse, postToolUse | — |

## Frozen contracts preserved

- **JSON parsing (`HooksJsonContext`):** Source-generated `System.Text.Json`, `MaxDepth = 128`, zero reflection.
- **Fail-open log:** `${AW_LOG_DIR:-$AW_STATE_DIR/logs}/failopen.log`, `0600` mode, symlink and FIFO refusal (`O_NOFOLLOW` + non-blocking seek check), locked `.1` rotation past `AW_FAILOPEN_MAX_BYTES` (default 1 MiB), allowlisted zero-payload cause tokens only.
- **Hook costs & budget skip:** `$AW_STATE_DIR/hook-costs/<sid>.jsonl` (schema v1, `0700`/`0600`, `.full` cap, 14-day retention, `hook-costs/wd/<call>` watchdog markers -> `"wd":1`) and `$AW_STATE_DIR/meta/hook-costs/over/<sid>.<hook>` (`enforce skip` on frozen advisory hooks `judge-health`, `sindri-nudge`, `sindri-tasks`).

## Error catalogue (`AW-HOOK-001..012`)

| Code | Kind | Meaning |
|---|---|---|
| `AW-HOOK-001` | Invalid | Invalid CLI arguments |
| `AW-HOOK-002` | Invalid | Unknown provider or hook event |
| `AW-HOOK-003` | Invalid | Hook stdin could not be read |
| `AW-HOOK-004` | Invalid | Hook JSON payload failed parsing or depth limit (`MaxDepth = 128`) |
| `AW-HOOK-005` | Unavailable | Hook handler faulted and was isolated |
| `AW-HOOK-006` | Unavailable | Hook handler exceeded watchdog timeout |
| `AW-HOOK-007` | Unavailable | Judge circuit breaker is open |
| `AW-HOOK-008` | Invalid | Identifier failed `SafeId` (`^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$`) |
| `AW-HOOK-009` | Unavailable | Hook binary missing in sandbox |
| `AW-HOOK-010` | Invalid | Provider hook configuration is corrupt |
| `AW-HOOK-011` | Unavailable | Hook install failed for one or more providers |
| `AW-HOOK-012` | Invalid | `AW_HOOK_LEGACY` is retired |

## NativeAOT smoke

```bash
bash src/Hooks/aot-smoke/run.sh
```

The smoke ends with the time of each of the 33 hooks that used to be bash scripts. To measure with more calls:

```bash
python3 src/Hooks/aot-smoke/latency.py artifacts/aot-hooks-smoke/bin/aw-hook --samples 100
```

The budget is 25 ms at p95 for the hook's own work. That is the CPU time of the `aw-hook` process without the programs it starts.
CPU time leaves out waiting, so the table also shows the end-to-end wall time, which has no budget. Compare it with the
`/usr/bin/true` line, which shows how busy the computer is. The script exits 3 when a hook is over the budget.
