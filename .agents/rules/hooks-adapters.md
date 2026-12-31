---
description: Hook installation — per-provider adapters, the hook inventory, cost records
globs:
  - "config/hooks/**"
  - "config/settings.json"
  - "providers/**/install-hooks.sh"
  - "scripts/install-*.sh"
paths:
  - "config/hooks/**"
  - "config/settings.json"
  - "providers/**/install-hooks.sh"
  - "scripts/install-*.sh"
alwaysApply: false
---

# Hook Adapter Rules

Safety hooks run automatically via each provider's hook system (Claude Code, Codex, Cursor, Antigravity). Hook logic is written once in `config/hooks/*.sh` against the Claude Code protocol (JSON on stdin, exit 2 = deny). Claude Code runs those scripts directly; for Codex, Cursor and Antigravity an adapter translates the host's hook I/O to that protocol. The full event mapping (including unmapped levers) is in `config/hooks/adapters/README.md`. Protocol, exit codes and fail-open logging: `.agents/rules/hooks-protocol.md`.

## Per-Provider Adapters

| Provider | Hook config | Adapter | Installer |
|----------|-------------|---------|-----------|
| Claude Code | `~/.claude/settings.json` `hooks` (`PreToolUse`, `SessionStart`, …) | none — canonical scripts run directly from `~/.claude/hooks/` | `providers/claude/install-hooks.sh` |
| Codex | `~/.codex/hooks.json` | `config/hooks/adapters/codex.sh` | `providers/codex/install-hooks.sh` |
| Cursor | `~/.cursor/hooks.json` (`beforeShellExecution`, `sessionStart`, `stop`, …) | `config/hooks/adapters/cursor.sh` | `providers/cursor/install-hooks.sh` |
| Antigravity | `~/.gemini/config/hooks.json` (named hooks: `PreToolUse`, `SessionStart`, `PreInvocation`, `Stop`, …) | `config/hooks/adapters/antigravity.sh` | `providers/antigravity/install-hooks.sh` |

An adapter reads the host's stdin, normalizes it to `{"tool_name": "...", "tool_input": {...}}`, `cd`s to the session's working directory, exports `AW_PROVIDER=codex|cursor|antigravity`, runs the canonical hook, and maps its exit code/stdout back to the host's allow/deny response. `config/hooks/adapters/common.sh` holds shared parsing; `install-lib.sh` holds the install helpers (`aw_hooks_init`, `aw_hooks_stage`, `aw_hook_set`, `aw_hook_unset`).

Put provider-specific parsing in the adapter, not the canonical hook. The one exception is data the adapter can't provide from stdin. For example, `context-guard.sh` falls back to Codex rollout `token_count` lines when the transcript has no Claude `assistant` line, and `done-gate.sh` falls back to `last_assistant_message`. Such fallbacks must leave Claude Code behavior unchanged. List every one of them in the adapters README.

`setup.sh` runs `providers/<name>/install-hooks.sh` for each selected provider, then the lever installers (see `planning/PROVIDERS.md`).

**Provider facts:**
- **Codex** only runs hooks you have trusted. After installing, open `codex`, run `/hooks`, and trust the `aw:*` entries. Codex stores trust in `config.toml` as `[hooks.state."<hooks.json>:<event>:<group>:<handler>"] trusted_hash`, a key by position and a hash of the matcher, command text and timeout. So an installer must never move an entry or reword its command: `merge_hook` replaces an owned entry in place, and `aw_hook_set` quotes the adapter and script paths the same way for every installer. Change what a hook does by editing the script behind its path, not the command line; a changed command needs trust again (`providers/tests/codex-hooks-stable.test.sh`).
- **Cursor** runs user hooks from `~/.cursor/`, so the adapter `cd`s to `cwd` → `workspace_roots[0]` → `$CURSOR_PROJECT_DIR`. Cursor blocks the action when a hook returns invalid or missing JSON, so the adapter always prints valid JSON and falls back to `allow` on its own errors.
- **Antigravity** (`agy`) denies a tool when a PreToolUse hook prints `{}` or nothing, so its adapter always prints `{"decision": …}` and falls back to `allow` on its own errors. `providers/antigravity/install-hooks.sh` installs the base hooks; `config/hooks/adapters/README.md` lists the other hooks it gets.
- Codex, Cursor and Antigravity copies of the scripts go to `~/.agentic-workflow/hooks/` (with `adapters/` and `lib/locks.sh`). Every entry ends in `# aw:<id>`, and `config/lib/merge-hook.sh` only touches entries carrying its own tag. A config file that is empty counts as a missing one. A file that isn't one JSON object is refused by name and stays as it was.

## Hook Files

All hook scripts live in `config/hooks/`:

| File | Type | Matcher |
|------|------|---------|
| `block-destructive.sh` | PreToolUse | `Bash` |
| `block-push-main.sh` | PreToolUse | `Bash` |
| `block-worktree-add.sh` | PreToolUse | `Bash`; Claude Code also `EnterWorktree\|Agent` (denies EnterWorktree without `path` and Agent with `isolation: "worktree"` in a Sindri-profiled repo; Codex, Cursor and Antigravity have no such tools) |
| `detect-secrets.sh` | PreToolUse | `Bash` |
| `rtk-rewrite.sh` | PreToolUse | `Bash` |
| `git-context.sh` | SessionStart | — |
| `sindri-nudge.sh` | SessionStart | — |
| `sindri-tasks.sh` | UserPromptSubmit (Claude Code; Codex through the adapter; Cursor: none) | — |
| `prompt-sort.sh` | UserPromptSubmit | — |
| `meta-stop-gate.sh` | Stop | — |
| `meta-outbox.sh` | PostToolUse | `SendMessage` |
| `meta-lane-gate.sh` | UserPromptSubmit, Stop (Codex); sessionStart, postToolUse, stop (Cursor) | — |
| `session-id-report.sh` | SessionStart (Codex); sessionStart (Cursor) | — |
| `fleet-state.sh` | SessionStart, UserPromptSubmit, PermissionRequest, Notification, PostToolUse, Stop, SessionEnd (Claude; Codex and Cursor in CO-1b) | PostToolUse: `.*` |
| `retry-gate.sh` | PreToolUse (`scripts/install-retry-guard.sh`, every provider; Cursor `preToolUse`) | `.*` |
| `retry-record.sh` | PostToolUseFailure + PostToolUse (Codex: PostToolUse; Cursor: `postToolUseFailure` + `postToolUse`) | `.*` |
| `dup-script-gate.sh` | PreToolUse (`scripts/install-dup-script-guard.sh`, every provider; Cursor `preToolUse`) | `Bash\|Write` (Codex `.*`) |
| `heavy-nudge.sh` | PreToolUse (`scripts/install-heavy-nudge.sh`, Claude/Codex/Cursor; Cursor `preToolUse` `Shell`), advisory-only nudge to wrap raw `dotnet`/`xcodebuild`/`ios-sim`/`playwright` commands with `heavy` and honor `-m` caps (#7482) | `^Bash$` (Codex `.*`, Cursor `Shell`) |
| `hook-run.sh` | not a hook: the Claude cost wrapper in front of the wrapped lever hooks (`aw_hook_cost_wrapped`, never the Bash safety group); docs/hooks/hook-costs.md | — |

Each provider's `install-hooks.sh` installs them by copying, not symlinking, so they survive repo moves. Claude Code's copies go to `~/.claude/hooks/`, and Codex and Cursor copies go to `~/.agentic-workflow/hooks/`. The script then registers the command in that provider's hook config, wrapped by the adapter for Codex and Cursor.

**Lever hooks** (context-guard, done-gate, scope-gate, external-write-guard, wake gating, judge-health, prompt-sort, sindri-nudge, sindri-tasks, trait-check) are installed by `scripts/install-*.sh --provider claude|codex|cursor`, with `claude` as the default. `setup.sh` runs them for each selected provider. A lever with no equivalent event on a provider prints `skipped for <provider>` and writes nothing. For example, context-guard is skipped on Cursor.

`providers/{claude,codex}/install-hooks.sh --target-dir DIR` installs into DIR as an agent config home (a separate-login home, SB-8): `DIR/settings.json` or `DIR/hooks.json`, scripts under `DIR/hooks/`, and command strings that name `DIR/hooks`. The owner's `~/.claude`, `~/.codex` and state dir are not touched; a missing DIR exits 2 with usage. Test: `providers/tests/install-hooks-target.test.sh`.

Tests (all run under a temp `HOME`): `config/hooks/tests/{codex-adapter,cursor-adapter,antigravity-adapter,failopen,provider-install-hooks,probe-log,judge-health,sindri-nudge,sindri-tasks,meta-hooks,fleet-state,hook-inventory}.test.sh`, plus `config/lib/tests/{prompt-sort,install-prompt-sort,trait-check,install-trait-check}.test.sh` (run through the `config/lib/tests/*.test.sh` glob).

## Probe Hook (cheap-agent-harness rollout step 0.5)

`probe-log.sh <Event>` appends raw hook stdin to `~/.agentic-workflow/probe/<Event>.jsonl`. It prints nothing and always exits 0. `scripts/probe.sh on|off|status` installs and removes it on `UserPromptSubmit`, `Stop`, `SubagentStop`, `TeammateIdle`, `SubagentStart`, `PermissionRequest`, `Notification`, `SessionStart`, `SessionEnd`, and `PreToolUse`/`PostToolUse` (matcher `Agent|SendMessage`). The last four are the aw:fleet hook's events (a payload change shows up in the probe log first); `tests/fixtures/fleet-input/` holds real scrubbed payloads of them. Every probe command ends in `# aw:probe`, and `config/lib/merge-hook.sh` only ever touches commands with its own tag. `scripts/probe.sh --provider codex|cursor on|off|status` installs the Codex/Cursor equivalents (no TeammateIdle; Cursor entries use the adapter's `--raw` mode) and logs to `probe/<provider>/`.

`prompt-sort.sh` (`# aw:prompt-sort`) is the prompt sorter's UserPromptSubmit hook. It sorts the real prompt with `judge prompt-sort` (one Jev request), prints a scaffold note only when a scaffold switch is on and fires, never prints skill names, always exits 0, and ends itself after `AW_PROMPT_SORT_BUDGET_MS` of wall-clock time (default 4000, counted from the hook's start): a watchdog kills the script and the judge under it and logs `timeout` to the fail-open log. Host timeout 10 s (Claude Code and Codex), a backstop the budget ends well before. A non-zero exit or crash of the judge is swallowed. Skips machine text, slash commands and `AW_JUDGE_CHILD`. Install opt-out: `AW_NO_PROMPT_SORT=1`.

`sindri-nudge.sh` (`# aw:sindri-nudge`) is installed by `scripts/install-sindri-hooks.sh --provider X` (the providers run it, because the C# Sindri is always installed). It runs `sindri repo status --nudge`, which reads the live profile read-only and never writes the ledger, prints at most one line, kills the CLI after `AW_SINDRI_NUDGE_BUDGET_MS` (default 4000, logging `timeout`), always exits 0, and is silent outside git, without sindri, before any approval, for an onboarded repo (a linked worktree counts), on any error, and for `AW_JUDGE_CHILD` / `AW_SINDRI_CHILD` sessions.

`sindri-tasks.sh` (`# aw:sindri-tasks`, installed by the same `install-sindri-hooks.sh`) tells a session once that a Sindri fix task is waiting on its branch (spec 2026-11-04-sindri-pr-review-page-design.md §8.2). It starts no .NET process: it reads the session id from the hook's stdin, the checkout's GitHub `origin` (https and ssh forms, lowercased) and branch through `git`, and `$AW_SINDRI_HOME/fix-tasks/<sha256 of "owner/repo:branch">.json`. It prints "Fix task <item> on #<pr> is waiting. `sindri review tasks` shows it." per task not in `fix-tasks/seen/<session id>` (item must be a 26-character ULID and pr digits, else the row is skipped; a session id outside `[A-Za-z0-9-]` is ignored) and records what it showed; seen files older than 7 days are pruned. Always exit 0, bounded at `AW_SINDRI_TASKS_BUDGET_MS` of wall-clock time (default 1500, the whole script; a spent budget kills it with its `git` and `jq` and logs `timeout`), silent for `AW_JUDGE_CHILD` / `AW_SINDRI_CHILD` and on any error. Per provider: Claude Code `UserPromptSubmit` (timeout 4 s); Codex `UserPromptSubmit` through `adapters/codex.sh`; Cursor none (`beforeSubmitPrompt` can't add context), so a Cursor session sees fix tasks through `sindri review tasks` and the Work item.

## Session state hook (`aw:fleet`)

`fleet-state.sh` writes one state file per session under `$AW_FLEET_DIR` for Sindri's session collector. `./setup.sh` installs it for all four providers (`--no-fleet` skips it).

- It never stores free text: no `tool_input`, message, prompt or response.
- It is advisory: it prints nothing and always exits 0.
- Off for one session: `AW_FLEET_DISABLE=1`. Events, file format and known limits: `docs/hooks/fleet-state.md`.

## Hook cost records

Every Codex and Cursor hook call, and every call of a wrapped Claude hook, appends one line to
`$AW_STATE_DIR/hook-costs/<session id>.jsonl`: hook, event, exit code, wall time in microseconds, stdout and stderr bytes.
Contract, fields and the list of wrapped Claude hooks: `docs/hooks/hook-costs.md`.

- The writer is `config/lib/hook-cost.sh` (`aw_hook_cost_record`), installed at `<hooks>/lib/`. It logs only, like failopen:
  a subshell, `set +eu`, output discarded, `|| true`, builtins only on the write path. It never stores payload text.
- Codex and Cursor: `aw_adapter_run` calls it after the hook, from the text it already captured. The `hooks.json` command lines
  don't change, so Codex trust is kept.
- Claude Code: `config/hooks/hook-run.sh <id> <script>` sits in front of the ids `aw_hook_cost_wrapped` lists
  (`config/hooks/adapters/install-lib.sh`). Build a Claude command with `aw_claude_hook_cmd`, never by hand, so a new lever
  gets the same rule. The Bash safety group and the per-tool hooks are never wrapped: a missing wrapper exits 127, which Claude
  treats as allow.
- `aw_install_failopen_lib` lays down `lib/hook-cost.sh`, `hook-run.sh` and `lib/VERSION` (the toolkit commit, the records'
  `hv`). `providers/claude/install-hooks.sh` copies the same files itself.
- While records are on, the hook runs with `AW_HOOK_CALL=<sid>:<pid>:<t0>`, the same value as the record's `call`. A hook
  that calls the judge passes it on, so a decision row joins its record. Never put it in a command line.
- Off: `AW_HOOK_COST_DISABLE=1`, or `AW_JUDGE_CHILD` set. Both turn the budget skip off too. Test: `config/hooks/tests/hook-costs.test.sh`.
- A hook that starts another watchdog hook (`done-gate`, `prompt-sort`, `sindri-tasks`, `sindri-nudge`) starts it through
  the cost wrapper, or with `AW_HOOK_CALL` unset (`env -u AW_HOOK_CALL`). A bare inner hook inherits the outer call's id, so
  the inner watchdog's kill would put `"wd":1` on the outer call's record.
- The budget skip goes by the hook id, not the script. The wrapper skips only the ids on the advisory list in
  `config/policy/hook-budgets.json` (`judge-health`, `sindri-nudge`, `sindri-tasks`). Never give one of
  those ids to a hook that can deny: `hook-run.sh aw:sindri-tasks <a gate that exits 2>` with the skip flag set exits 0
  and never runs the gate.

## Meta harness hooks (`/meta`)

`meta-stop-gate.sh` (`# aw:meta-stop-gate`, Stop) and `meta-outbox.sh` (`# aw:meta-outbox`, PostToolUse matcher `SendMessage`) are installed only by `scripts/install-meta.sh --provider claude` (`./setup.sh --with-meta`; Linux and macOS: aw-meta reads /proc on Linux and the system tools sysctl, vm_stat, ps and lsof on macOS, and any other OS gets AW-META-010 naming it), for Claude Code only: Codex and Cursor have no messages between sessions. Both exit 0 at once without `aw-meta` (`$AW_META_BIN`, default `$AW_STATE_DIR/bin/aw-meta`) and for every session except the one `aw-meta role-set` registered as the meta orchestrator (aw-meta decides that).

- `meta-stop-gate.sh` runs `aw-meta stop-check --session <session_id> --transcript <transcript_path> [--hook-active]`, which reads new inbound messages from the transcript (they reach no hook any other way) and lists what the meta still owes. aw-meta exit 1 → the hook exits 2 with the list on stderr, so the meta can't go idle with a reply owed. It blocks even when `stop_hook_active` is set: aw-meta's own loop guard lets an unchanged list through after `AW_META_STOP_MAX` (default 3) re-blocks in one turn and logs an incident; its warning comes back with exit 0 and the hook shows it as a `systemMessage`. Any other aw-meta exit fails open (`meta-exit-<N>`).
- `meta-outbox.sh` pipes the hook payload to `aw-meta outbox-record`, which closes the obligations a send answers. It always exits 0 and prints nothing.

The non-Claude lane hooks are installed user-wide by `scripts/install-meta.sh --provider codex|cursor` (through the adapters; Codex then needs the `/hooks` trust step):

- `meta-lane-gate.sh` (`# aw:meta-lane-gate`) acts only when `AW_META_TEAM` and `AW_META_LANE` are set (`scripts/meta-lane.sh` sets them in a lane's environment); anything else exits 0 at once, as does `AW_JUDGE_CHILD`, a missing aw-meta, or a session that is not the lane's own agent: no `AW_META_LANE_PID` (which `scripts/meta-lane.sh` exports in every lane, with `AW_META_LANE_AGENT` and `AW_META_LANE_PROC`), a Claude lane, or a nested instance (a `codex exec` the agent started). Both lane hooks take the lane's agent root as the ancestor whose parent is the lane script, whatever it is called (the npm install of Codex is a node wrapper), and treat a second agent-named stretch below it as nested. UserPromptSubmit/sessionStart/postToolUse run `aw-meta lane-inbox` (Codex: plain stdout; Cursor: `additionalContext`). Stop pipes the text after the last `REPLY TO META:` line of `last_assistant_message` to `lane-reply --stdin`, (once per reply: a checksum in `lane-sessions/<lane>.replied`, cleared when new mail is delivered, by `lane-inbox` or by a `lane-stop-check` block showing a new owed list), then runs `lane-stop-check`: exit 1 → the hook exits 2 with the reason on stderr; every other exit passes (`lane-inbox-exit-<N>`, `lane-reply-exit-<N>`, `lane-stop-check-exit-<N>` are logged).
- `session-id-report.sh` (`# aw:session-id-report`) writes the `session_id` atomically (0600) to `lane-sessions/<lane>` for a lane, and to `$AW_SINDRI_HOME/launches/<launchId>.session-id` when `AW_SINDRI_LAUNCH` is set; otherwise exit 0 at once. Causes: `field-missing`, `id-invalid`, `lane-name-invalid`, `launch-id-invalid`, `write-failed`, plus the input causes.

Contract: `docs/csharp/meta.md`. Tests: `config/hooks/tests/meta-hooks.test.sh` (a stub aw-meta, directly and through both adapters) and `failopen.test.sh`.
