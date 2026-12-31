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
aw-hook <event> --provider <claude|codex|cursor|antigravity> [--sandbox] [--exclude <csv>] [--raw]
aw-hook exec --provider <p> [--event <e>] [--raw] <script> [args...] [# aw:<id>]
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
- `aw-hook exec` (PR 1–2 bridge): Rejects any script resolving outside the installed hooks directory (`AW_HOOKS_DIR`, else `$AW_STATE_DIR/hooks`, else `$HOME/.agentic-workflow/hooks`), including relative traversal and symlink escapes.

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
