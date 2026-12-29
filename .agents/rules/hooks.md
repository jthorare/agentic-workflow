---
description: Safety and context hooks — per-provider adapters, protocols, installation
globs:
  - "config/hooks/**"
  - "config/settings.json"
paths:
  - "config/hooks/**"
  - "config/settings.json"
alwaysApply: false
---

# Hooks Rules

Safety hooks run automatically via each provider's hook system (Claude Code, Codex, Cursor, Antigravity). Hook logic is written once in `config/hooks/*.sh` against the Claude Code protocol (JSON on stdin, exit 2 = deny). Claude Code runs those scripts directly; for Codex, Cursor and Antigravity an adapter translates the host's hook I/O to that protocol. The full event mapping (including unmapped levers) is in `config/hooks/adapters/README.md`.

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
- **Antigravity** (`agy`) denies a tool when a PreToolUse hook prints `{}` or nothing, so its adapter always prints `{"decision": …}` and falls back to `allow` on its own errors. Only the base hooks are installed; lever installers skip it.
- Codex, Cursor and Antigravity copies of the scripts go to `~/.agentic-workflow/hooks/` (with `adapters/` and `lib/locks.sh`). Every entry ends in `# aw:<id>`, and `config/lib/merge-hook.sh` only touches entries carrying its own tag. A config file that is empty counts as a missing one. A file that isn't one JSON object is refused by name and stays as it was.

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

## Hook Protocols

**PreToolUse protocol:**
- Scripts read JSON from stdin: `{"tool_name": "...", "tool_input": {...}}`
- Exit 0 = allow the tool call to proceed
- Exit 2 = deny with the reason on stderr (Claude Code shows only stderr on a deny; the Codex and Cursor adapters join stdout and stderr)

**SessionStart protocol:**
- No stdin input — scripts receive no data from the host (adapters discard any provider payload)
- Output context or information to stdout (the host injects it at session start)
- Exit code is ignored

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
| `hook-run.sh` | not a hook: the Claude cost wrapper in front of the wrapped lever hooks (`aw_hook_cost_wrapped`, never the Bash safety group); docs/hooks/hook-costs.md | — |

Each provider's `install-hooks.sh` installs them by copying, not symlinking, so they survive repo moves. Claude Code's copies go to `~/.claude/hooks/`, and Codex and Cursor copies go to `~/.agentic-workflow/hooks/`. The script then registers the command in that provider's hook config, wrapped by the adapter for Codex and Cursor.

**Lever hooks** (context-guard, done-gate, scope-gate, external-write-guard, wake gating, judge-health, prompt-sort, sindri-nudge, sindri-tasks, trait-check) are installed by `scripts/install-*.sh --provider claude|codex|cursor`, with `claude` as the default. `setup.sh` runs them for each selected provider. A lever with no equivalent event on a provider prints `skipped for <provider>` and writes nothing. For example, context-guard is skipped on Cursor.

`providers/{claude,codex}/install-hooks.sh --target-dir DIR` installs into DIR as an agent config home (a separate-login home, SB-8): `DIR/settings.json` or `DIR/hooks.json`, scripts under `DIR/hooks/`, and command strings that name `DIR/hooks`. The owner's `~/.claude`, `~/.codex` and state dir are not touched; a missing DIR exits 2 with usage. Test: `providers/tests/install-hooks-target.test.sh`.

Tests (all run under a temp `HOME`): `config/hooks/tests/{codex-adapter,cursor-adapter,antigravity-adapter,failopen,provider-install-hooks,probe-log,judge-health,sindri-nudge,sindri-tasks,meta-hooks,fleet-state,hook-inventory}.test.sh`, plus `config/lib/tests/{prompt-sort,install-prompt-sort,trait-check,install-trait-check}.test.sh` (run through the `config/lib/tests/*.test.sh` glob).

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

## Images for the judge

Four hooks attach images to their judge input: `done-gate.sh` (`ask-check`: the PNG/JPEG files the last assistant turn opened with `Read`, from the transcript tail it already reads; none under Codex/Cursor, which send no `transcript_path`), `scope-gate.sh` (`brief-scope`: absolute image paths named in the goal or the dispatch prompt), `send-gate.sh` (`wake-gate`: named in the message) and `prompt-sort.sh` (named in the prompt; a pasted `[Image #1]` has no path). `trait-check.sh` adds nothing: the judge reads an edited PNG/JPEG `--file` as an image itself. The text sources share `config/lib/image-paths.sh` (`aw_image_paths <text> <hook>`: existing absolute `.png`/`.jpg`/`.jpeg` files under the checkout of the hook's cwd, deduped, last named first, at most 4 files and 4 MiB by `wc -c`); done-gate feeds its list through `aw_image_files` with the same limits and the checkout of its cwd as the root. Every path is resolved through its symlinks (no `readlink -f`/`realpath`, for macOS) and must really be under the checkout's real path; a file outside it is never sent and is counted as dropped. A hook adds `images` and `imagesBestEffort: true` to its `jq` input (`aw_images_attach`) only when it found an image, so a call without images is today's input byte for byte, and no hook gets a new argument, exit code, stderr line or stdout field. When more than 4 were found, the newest 4 go and one line `{"event":"image-paths","input":{"hook","sent","dropped"}}` goes to `probe/image-paths.jsonl` (only if the probe directory exists). The hooks source `lib/image-paths.sh` from `<hooks>/lib` or `<hooks>/../lib` like `failopen.sh` (every installer copies both: `aw_install_failopen_lib`, `providers/claude/install-hooks.sh`, `scripts/install-judge-hooks.sh`) and, if it is missing, send no images. Tests: `config/lib/tests/{image-paths,done-gate,scope-gate,send-gate,prompt-sort}.test.sh`, `judge-cs-hook-surface.test.sh` (a stub Jev through `AW_JUDGE_JEV_URL`).

The three watchdog hooks (`done-gate.sh`, `prompt-sort.sh`, `sindri-tasks.sh`; #3778) kill a timed-out script and everything under it with `_aw_kill_tree <pid>` from `config/lib/kill-tree.sh`. It kills by pid only (`pgrep -P`, never a name match) and freezes each process before it lists the children. They source it from `<hooks>/lib` or `<hooks>/../lib`, and every installer copies it beside `failopen.sh` and `image-paths.sh`. When the file is missing, each hook defines the lib's one-line definition itself, word for word, so a timeout still leaves no judge running. A fix goes in the lib and in that fallback line of all three hooks; `config/lib/tests/kill-tree.test.sh` fails when a copy differs. A hook that ends itself on a budget logs the cause `timeout` through `aw_failopen`: with the cost wrapper's `AW_HOOK_CALL` set, that call also marks the call, and its cost record gets `"wd":1` (`docs/hooks/hook-costs.md` "Watchdog kills"). `aw-meta` budgets those calls apart from the time p95, so a new watchdog hook must log `timeout` at its kill. A hook that returns in time ends its watchdog with `KILL`, never `TERM`: a host can start the hook with `TERM` ignored, and the watchdog inherits that (#5356). Its own `TERM` and `INT` traps use `KILL` too: they can run while the watchdog is stopped, and a stopped process never acts on `TERM`. A watchdog that fired is never ended by the hook, because it still has to kill the children. That holds for the `TERM` and `INT` traps too: a watchdog ended between its `STOP` and its `KILL` leaves that process stopped for good (#5432). The trap sends the watchdog `STOP`, then reads `.wd-fired` (written before the kill starts): there it sends `CONT` and leaves the watchdog, absent it ends the watchdog right there, before it kills the script's tree. A wrapper with no temp dir (`mkdir` failed) has no `.wd-fired`. Its trap leaves the watchdog always, and its normal end leaves it when the script died of a `KILL` (exit 137); a watchdog that wakes at its budget and finds the script gone ends without a `timeout` row. `meta-stop-gate.sh` does the same when it has no output file for the watchdog's `.fired` mark: an `aw-meta` that died of a `KILL` counts as killed by the watchdog, and the hook waits for the watchdog. For the same reason a watchdog ignores `TERM` from the moment its budget is spent, because the host's `TERM` reaches the whole process group; that covers `meta-stop-gate.sh`'s watchdog, which runs where there is no `timeout`.

## Trait check (opt-in)

`trait-check.sh` checks a repo's **traits** against what an agent changed. A trait is one rule per file. It lives in `<repo>/.agents/traits/<name>.yaml`, which is shared, or in `~/.agentic-workflow/traits/<repo>/<name>.yaml`, a private draft overlay that wins when the names match. `<repo>` is the main checkout's directory name, so worktrees share the overlay.

```yaml
version: 1                                       # file format version; only 1 is read
name: no-raw-sql-in-handlers                     # kebab-case; must match the file name
subject: RPC handlers
requirement: Handlers call a Repo; they never build SQL themselves.
purpose: Keeps queries reviewable and testable in one place.
applicability: Files that define RPC handlers.   # optional
guidance: Move the query into the slice's Repo.ts. # optional, shown as "Fix:"
context: Examples and sources for the judge.     # optional
paths: ["packages/services/src/**/*.ts"]         # optional globs; omitted = every file
trigger: '(?i)\b(select|insert|update|delete)\b' # optional regex; the chunk must match it or the trait isn't asked
severity: block                                  # block | warn
```

`judge trait-check` diffs the change (untracked files included) and asks Jev (TypeSafe System One, key `TYPESAFE_API_KEY` env or keychain `agentic-workflow-typesafe`) one choice question per trait per diff chunk: compliant, violation, not-applicable, or inconclusive.
- **PostToolUse** (edit tools): the edited files vs HEAD, `p(violation) ≥ 0.6`, any severity. Exit 2 sends the findings back as feedback. Each file is judged in **its own repo** (git run from the file's directory, or its nearest existing parent), against that repo's traits and overlay, so a session started in repo A that edits repo B by absolute path gets B's traits. A file in no repo is ignored. A finding in another repo names its file by absolute path.
- **Stop**: the branch vs its merge base with `origin/main`, `p ≥ 0.8`, `severity: block` only, for the working directory's repo **and every other repo this session edited files in**. The hook passes the host's `session_id` as `--session`; each edit appends its repo to `~/.agentic-workflow/judge/trait-check/sessions/<session_id>.repos`, and Stop reads it back. Exit 2 makes the agent continue once (`stop_hook_active` exits 0).
- A `trigger` (optional, .NET regex, multiline, 1 s timeout) is matched against each diff chunk (hunk header and lines) or scanned file before the trait is asked about it; no match skips the trait for that chunk with no Jev call. A run's skips are one line `{"event":"trigger-skipped","mode","count","traits":{name:n}}`. An invalid trigger logs `{"event":"trait-trigger-invalid","trait","file","error"}` and the trait is judged as if it had none.
- Verdicts are cached in `~/.agentic-workflow/judge/trait-check/verdicts.sqlite` for 7 days (at most 100,000). The key is the trait file's bytes, the question, the chunk's path and text (hunk line numbers left out), and the Jev model id, so Stop's re-check of an unchanged branch asks Jev only about what changed. A hit is logged as an assessment with `cached: true`; every assessment carries `hash` (the chunk's hash, 16 hex). A failed or `jev-unavailable` call is never cached, and the cache isn't read when Jev is excluded. A run logs `{"event":"verdict-cache","mode","hits","misses"}`.
- A file opts out of a trait with `// trait-ignore-file <name>: <reason>` in its leading comment block.
- A repo with no traits costs one `git rev-parse`. Jev being down or the key missing fails open (`jev-unavailable`). Every hook assessment is logged to `~/.agentic-workflow/judge/trait-check/log.jsonl`, and so is every repo or file the check passed over: `{"event":"skipped","mode","repo"|"path","reason"}` with reason `not-in-a-repo`, `no-traits`, `no-file-in-scope` (no edited file matches a trait's `paths`), `no-change-in-scope` or `operation-in-progress` (a merge or rebase).
- **Scan** (by hand, not a hook): `judge trait-check --scan [--path <pathspec>...] [--trait <name>...]` judges whole tracked files as if newly added, to find existing debt. It reports both severities at `p ≥ 0.8`, one JSON line per finding on stdout, and logs no assessments.

Install with `scripts/install-trait-check.sh --provider claude|codex|cursor` (`--uninstall` to remove it). `setup.sh` never runs this lever.

`block-destructive.sh`, `detect-secrets.sh` and `block-worktree-add.sh` block (exit 2) when a tool they read the command with fails: stopped, killed or missing. Only exit 2 blocks, so any other exit would let the command run unchecked. An unreadable payload (`jq`) still fails open and is logged, below.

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

## Adding a New Hook

The steps below apply to **PreToolUse hooks**. SessionStart hooks have different behavior: they receive no stdin, write informational output to stdout, and their exit code is ignored.

**PreToolUse hook steps:**

1. Create the script in `config/hooks/<name>.sh` — make it executable (`chmod +x`)
2. Read JSON from stdin: `input=$(cat)` then parse with `jq`
3. Exit 0 to allow the action, exit 2 to block with the reason on stderr
4. Register it in each `providers/<name>/install-hooks.sh` (or a `scripts/install-*.sh --provider` lever installer) via `aw_hook_set`; skip providers whose hook system lacks the event and record it in the `config/hooks/adapters/README.md` mapping table
5. Document it in this file and in AGENTS.md's `config/` directory comment

**Never put payload-sized text on argv** (#4300, #4308). Linux caps one argument (and one env string) at 128 KiB. Past it, exec fails, the
hook gets empty output and fails open: a padded `rm -rf` passed the Cursor adapter, and a long message skipped send-gate. Pipe the
payload to `jq` on stdin and pass other big strings as `--rawfile name <(printf '%s' "$VAR")` (or `--slurpfile` for JSON). Keep `--arg`
/ `--argjson` for short values: ids, event names, paths, fixed reasons. Shell functions and builtins (`printf`, `echo`) are fine; the limit
is on exec. A hook test for a new input path adds a 200 KB row. Short text a hook builds itself is exempt: `done-gate-annotate.sh`
(fixed text plus the brief quote cut to 120 characters), `context-guard.sh`'s and `retry-gate.sh`'s `--arg m "$MSG"`.

## Probe Hook (cheap-agent-harness rollout step 0.5)

`probe-log.sh <Event>` appends raw hook stdin to `~/.agentic-workflow/probe/<Event>.jsonl`. It prints nothing and always exits 0. `scripts/probe.sh on|off|status` installs and removes it on `UserPromptSubmit`, `Stop`, `SubagentStop`, `TeammateIdle`, `SubagentStart`, `PermissionRequest`, `Notification`, `SessionStart`, `SessionEnd`, and `PreToolUse`/`PostToolUse` (matcher `Agent|SendMessage`). The last four are the aw:fleet hook's events (a payload change shows up in the probe log first); `tests/fixtures/fleet-input/` holds real scrubbed payloads of them. Every probe command ends in `# aw:probe`, and `config/lib/merge-hook.sh` only ever touches commands with its own tag. `scripts/probe.sh --provider codex|cursor on|off|status` installs the Codex/Cursor equivalents (no TeammateIdle; Cursor entries use the adapter's `--raw` mode) and logs to `probe/<provider>/`.

`prompt-sort.sh` (`# aw:prompt-sort`) is the prompt sorter's UserPromptSubmit hook. It sorts the real prompt with `judge prompt-sort` (one Jev request), prints a scaffold note only when a scaffold switch is on and fires, never prints skill names, always exits 0, and ends itself after `AW_PROMPT_SORT_BUDGET_MS` of wall-clock time (default 4000, counted from the hook's start): a watchdog kills the script and the judge under it and logs `timeout` to the fail-open log. Host timeout 10 s (Claude Code and Codex), a backstop the budget ends well before. A non-zero exit or crash of the judge is swallowed. Skips machine text, slash commands and `AW_JUDGE_CHILD`. Install opt-out: `AW_NO_PROMPT_SORT=1`.

`sindri-nudge.sh` (`# aw:sindri-nudge`) is installed by `scripts/install-sindri-hooks.sh --provider X` (the providers run it, because the C# Sindri is always installed). It runs `sindri repo status --nudge`, which reads the approved profile read-only and never writes the ledger, prints at most one line, kills the CLI after `AW_SINDRI_NUDGE_BUDGET_MS` (default 4000, logging `timeout`), always exits 0, and is silent outside git, without sindri, before any approval, for an onboarded repo (a linked worktree counts), on any error, and for `AW_JUDGE_CHILD` / `AW_SINDRI_CHILD` sessions.

`sindri-tasks.sh` (`# aw:sindri-tasks`, installed by the same `install-sindri-hooks.sh`) tells a session once that a Sindri fix task is waiting on its branch (spec 2026-11-04-sindri-pr-review-page-design.md §8.2). It starts no .NET process: it reads the session id from the hook's stdin, the checkout's GitHub `origin` (https and ssh forms, lowercased) and branch through `git`, and `$AW_SINDRI_HOME/fix-tasks/<sha256 of "owner/repo:branch">.json`. It prints "Fix task <item> on #<pr> is waiting. `sindri review tasks` shows it." per task not in `fix-tasks/seen/<session id>` (item must be a 26-character ULID and pr digits, else the row is skipped; a session id outside `[A-Za-z0-9-]` is ignored) and records what it showed; seen files older than 7 days are pruned. Always exit 0, bounded at `AW_SINDRI_TASKS_BUDGET_MS` of wall-clock time (default 1500, the whole script; a spent budget kills it with its `git` and `jq` and logs `timeout`), silent for `AW_JUDGE_CHILD` / `AW_SINDRI_CHILD` and on any error. Per provider: Claude Code `UserPromptSubmit` (timeout 4 s); Codex `UserPromptSubmit` through `adapters/codex.sh`; Cursor none (`beforeSubmitPrompt` can't add context), so a Cursor session sees fix tasks through `sindri review tasks` and the Work item.

## Session state hook (`aw:fleet`)

`fleet-state.sh` (`# aw:fleet`) is the session collector's state source (spec `docs/superpowers/specs/2026-10-16-sindri-session-collector-design.md` 5.1, 5.2, 5.4; reader: Sindri's `FleetStateFiles`). It is installed only by `scripts/install-fleet.sh --provider claude` (`./setup.sh --with-fleet`, opt-in; `--uninstall` removes exactly the `# aw:fleet` entries and the copied script, never the state files, which the collector prunes). Codex and Cursor arrive with CO-1b; their install prints `skipped for <provider>`.

- **Writes** `$AW_FLEET_DIR/<AgentId>/<sessionId>.json` (default `$AW_STATE_DIR/fleet`; file 0600, directories 0700 with a `.aw-fleet` marker; `mktemp` + `mv` under `umask 077`), valid against `schemas/fleet-state.schema.json`. `AW_HOOK_PROVIDER` unset or `claude` is `claude-code`; `codex` and `cursor` as they are; any other value writes nothing.
- **Events (Claude):** `SessionStart` and `Stop` idle (a `SessionStart` with `source` `compact` keeps the file as it is, and writes running when there is no readable one: Claude summarizes in the middle of a turn, #7003), `UserPromptSubmit` running, `PermissionRequest` asking approval with the tool name, `Notification` `permission_prompt` writes nothing (the `PermissionRequest` of the same prompt already wrote asking with the tool, and this notification arrives seconds later, so after a quick approval it would undo `running`), `elicitation_dialog` asking input, `idle_prompt` idle (other types write nothing), `SessionEnd` ended. `PostToolUse` (every tool call) writes running only when the file says asking, and otherwise exits before `jq`: the session id and event come out of the payload with a bash regex, then one `grep -q`.
- **Never stores free text:** not `tool_input`, the notification `message`, the prompt or a response. The tool name is kept only when it matches `[A-Za-z0-9_.:-]{1,64}`.
- **Advisory:** prints nothing on stdout, stderr is closed, always exits 0, so it does not call `failopen`. A bad payload, an id that fails the pattern or an unwritable directory is a silent exit 0 with no file. `AW_FLEET_DISABLE=1` and `AW_JUDGE_CHILD` write nothing.
- **`agentPid` and `agentStartTicks`:** the first ancestor (at most 8 steps up from the hook's parent, through `/proc/<pid>/stat`) whose argv[0] basename, exe path (`/claude/versions/`) or comm is the provider's agent; `null` where `/proc` is missing or nothing matches. `env` is `{}` (the macOS allowlist is CO-5).
- **Known limits:** in Claude Code 2.1.302 a denied permission and an Esc at the dialog fire no hook event at all (not even `Stop`), so the file stays `asking` until the next event (re-probed 2026-10-18 with all 31 non-worktree events hooked: a plain No and an Esc fire nothing; "No, and tell Claude…" with text fires `PostToolBatch`, whose `tool_response` carries the rejection text, then `Stop`, which already ends `asking`); the collector ends it two ways (spec 5.2): a Claude record status newer than the file's `at` wins (an Esc is expected to turn the record `idle`, not probed), and the transcript-mtime fallback (`SessionStateRules.Asking`, `Merge_transcript_fallback_waits_10s`) fires once the transcript is written more than 10 s after `at`. The fallback shows `running (estimated)`, not `idle`, so an `ASKING` row after an Esc or a deny is a wait for one of those, not a hook bug; a deny inside 10 s of the prompt waits for the next transcript write. `elicitation_dialog` is derived, not probed: if its notification lags like `permission_prompt`'s, an answer given first leaves `asking input` until the next event. 2.1.302 is the probed version. Two prompts open at once (parallel tool calls): approving one writes `running` while the other is still open; the hook has no per-request tracking.
- Tests: `config/hooks/tests/fleet-state.test.sh` (SERIAL in `scripts/ci/bash-tests.sh`: it asserts under 100 ms per event) and `scripts/tests/install-fleet.test.sh`, on the real Claude 2.1.302 payloads in `tests/fixtures/fleet-input/claude-code/` (`provenance.json` says which are captured and which are derived).

## Meta harness hooks (`/meta`)

`meta-stop-gate.sh` (`# aw:meta-stop-gate`, Stop) and `meta-outbox.sh` (`# aw:meta-outbox`, PostToolUse matcher `SendMessage`) are installed only by `scripts/install-meta.sh --provider claude` (`./setup.sh --with-meta`; Linux and macOS: aw-meta reads /proc on Linux and the system tools sysctl, vm_stat, ps and lsof on macOS, and any other OS gets AW-META-010 naming it), for Claude Code only: Codex and Cursor have no messages between sessions. Both exit 0 at once without `aw-meta` (`$AW_META_BIN`, default `$AW_STATE_DIR/bin/aw-meta`) and for every session except the one `aw-meta role-set` registered as the meta orchestrator (aw-meta decides that).

- `meta-stop-gate.sh` runs `aw-meta stop-check --session <session_id> --transcript <transcript_path> [--hook-active]`, which reads new inbound messages from the transcript (they reach no hook any other way) and lists what the meta still owes. aw-meta exit 1 → the hook exits 2 with the list on stderr, so the meta can't go idle with a reply owed. It blocks even when `stop_hook_active` is set: aw-meta's own loop guard lets an unchanged list through after `AW_META_STOP_MAX` (default 3) re-blocks in one turn and logs an incident; its warning comes back with exit 0 and the hook shows it as a `systemMessage`. Any other aw-meta exit fails open (`meta-exit-<N>`).
- `meta-outbox.sh` pipes the hook payload to `aw-meta outbox-record`, which closes the obligations a send answers. It always exits 0 and prints nothing.

The non-Claude lane hooks are installed user-wide by `scripts/install-meta.sh --provider codex|cursor` (through the adapters; Codex then needs the `/hooks` trust step):

- `meta-lane-gate.sh` (`# aw:meta-lane-gate`) acts only when `AW_META_TEAM` and `AW_META_LANE` are set (`scripts/meta-lane.sh` sets them in a lane's environment); anything else exits 0 at once, as does `AW_JUDGE_CHILD`, a missing aw-meta, or a session that is not the lane's own agent: no `AW_META_LANE_PID` (which `scripts/meta-lane.sh` exports in every lane, with `AW_META_LANE_AGENT` and `AW_META_LANE_PROC`), a Claude lane, or a nested instance (a `codex exec` the agent started). Both lane hooks take the lane's agent root as the ancestor whose parent is the lane script, whatever it is called (the npm install of Codex is a node wrapper), and treat a second agent-named stretch below it as nested. UserPromptSubmit/sessionStart/postToolUse run `aw-meta lane-inbox` (Codex: plain stdout; Cursor: `additionalContext`). Stop pipes the text after the last `REPLY TO META:` line of `last_assistant_message` to `lane-reply --stdin`, (once per reply: a checksum in `lane-sessions/<lane>.replied`, cleared when new mail is delivered, by `lane-inbox` or by a `lane-stop-check` block showing a new owed list), then runs `lane-stop-check`: exit 1 → the hook exits 2 with the reason on stderr; every other exit passes (`lane-inbox-exit-<N>`, `lane-reply-exit-<N>`, `lane-stop-check-exit-<N>` are logged).
- `session-id-report.sh` (`# aw:session-id-report`) writes the `session_id` atomically (0600) to `lane-sessions/<lane>` for a lane, and to `$AW_SINDRI_HOME/launches/<launchId>.session-id` when `AW_SINDRI_LAUNCH` is set; otherwise exit 0 at once. Causes: `field-missing`, `id-invalid`, `lane-name-invalid`, `launch-id-invalid`, `write-failed`, plus the input causes.

Contract: `docs/csharp/meta.md`. Tests: `config/hooks/tests/meta-hooks.test.sh` (a stub aw-meta, directly and through both adapters) and `failopen.test.sh`.

## A repo's exception to the external-write guard (`.agentic-workflow/hooks.json`)

`external-write-guard.sh` refuses `gh pr merge`, `gh pr comment` and `gh pr review` once a session continued without its user.
A repo can keep some of the three open for itself, with a file it checks in (schema: `schemas/repo-config/hooks.schema.json`):

```json
{
  "$schema": "../schemas/repo-config/hooks.schema.json",
  "version": 1,
  "externalWriteGuard": { "repo": "owner/name", "allowUnattended": ["gh pr merge", "gh pr comment", "gh pr review"] }
}
```

The hook stays on. Linear and Slack writes, pushes to main and the destructive-command hooks don't read this file.

- **Which version counts:** the one on the repo's default branch, as the checkout last fetched it (`refs/remotes/<remote>/HEAD`,
  else `main`, else `master`). An edit in the working copy or on an unmerged branch changes nothing.
  When several remotes point at the repo, each one that was ever fetched must allow the command.
- **Which repo:** the gh command must target `repo`, and a remote of the session's checkout must point at it on github.com. The
  copy of the file in a fork opens nothing there, because `repo` names the original.
- **How to write the command:** `gh pr merge 123 --squash -R owner/name`, or with the link of the pull request. A command that
  names no repo is always refused: the hook doesn't guess it from the folder or the remotes.
- **What it refuses:** a variable, `$(...)`, a backtick or a glob in the gh command, a flag it doesn't know, and a gh command in a
  loop, an `if`, `timeout`, `bash -c`, `eval` or `xargs`. Some things refuse anywhere in the call, because they can hide a second
  command: a heredoc, a backtick, `${...}`, `$(...)` in double quotes, a `#` comment after a command, and a redirect to anything
  but a plain file name. Write a long comment to a
  file in an earlier call and pass `--body-file`. With several gh commands in one call, each must pass, all for one repo.
- **Never open:** `--admin`, `--auto` and `--disable-auto`.
- **A bad file** (missing, broken JSON, another version, no `repo`) keeps the block. So does a payload without the session's
  folder. An unknown entry is ignored.

The refusal names the cause and the right form.

The guard stops mistakes. It doesn't stop an agent that wants to get around it: that agent can use `gh api`, a script file, or
write the session's mark (`auto_continued_at` under `$AW_STATE_DIR/judge/sessions/`) or the local git refs. The file also
works in every repo you clone, so a session there may merge and comment in that repo when its base branch says so.

**Cost:** the check runs only for a gh command that is about to be refused. It adds about 15 ms there, and nothing measurable to
other calls.

**Install:** the installed hook is a copy. On each computer the owner runs `bash scripts/install-external-write-guard.sh --provider all`
from a checkout on current `main`. That covers each of Claude Code, Codex, Cursor and Antigravity whose CLI is on PATH. Codex runs a
new or changed hook only after you trust it with `/hooks`.

**Fetch:** the hook never fetches. After every change to the file, fetch the remote that has the repo's address, in each repo the
sessions use. A plain `git fetch` may fetch another remote, and then an entry that was taken out still counts. Worktrees of one
repo share the fetch. In this repo the remote is the one for `jthorare/agentic-workflow`. A clone from before the move has only
the old address, which doesn't count. There, run this once:

```bash
git remote add jthorare https://github.com/jthorare/agentic-workflow.git
git fetch jthorare
```

An address with an SSH host alias (`git@github-work:owner/name`) doesn't count either. Add the https one beside it.

The adapters pass the folder and the command on, so the same file counts for all four. That is tested with payloads in each tool's
format, not in a live Codex, Cursor or Antigravity session.

## Limits removed in q93 (lane and meta hooks)

- `external-write-guard.sh` never denies in a meta-harness lane or the meta itself (`AW_META_TEAM` and `AW_META_LANE` both set): they work unattended and never get a human turn to clear `auto_continued_at`. Interactive sessions keep the block.
- `send-gate.sh`: in a lane or the meta (`AW_META_LANE` set), a message to `main`, `team-lead` or the team's `metaLane` skips wake gating. Queued items no longer expire (the 2 h expiry and `expired.jsonl` are gone).
- `outbox-flush.sh`: a queued item with a null `agentType` is the lead's own and matches the lead (no `teammate_name`) only, never a teammate.
- `done-gate.sh`: a done claim needs some evidence (URL, `npm`/`pytest`/`vitest`, `PR #n`, `dotnet`/`cargo`/`go` test or build output, "N passed"), without a brief; with a brief it passes. The acceptance-criteria prefix match is gone. It ends itself after `AW_DONE_GATE_BUDGET_MS` of wall-clock time (default 10000), kills the judge under it, logs `timeout` and exits 0; host timeout 25 s. It never auto-continues a session whose Stop input lists `background_tasks`: that session only waits (#6550).

## The send queue (`send-gate.sh`, `outbox-flush.sh`)

Installed by `scripts/install-wake-gating.sh`, Claude Code only. `send-gate.sh` (PreToolUse `SendMessage`) asks `judge wake-gate` and queues a held-back message in `judge/outbox/<session id>.jsonl`. `outbox-flush.sh` runs on `Stop` (the lead) and `TeammateIdle` (a teammate) (#6139).

- **A hook can't send a message.** It can only hold the sender for one more round (exit 2, stderr lists recipients and texts). It marks the listed items `held`. A held item never holds again, so there is no loop.
- **Never judged, so never queued:** `ACTION`, `BLOCKING`, `BLOCKER`, `VERDICT`, `verdict`, `blocking`, `changes requested`, `review: OK at <sha>` or `blocked at <sha>`, a question, a sentence that starts with `stop`, `do not` or `don't`. Also: the same text a second time, and any send to a recipient with a `held` item.
- **Attached text names its sender** and travels only with a send of that sender to that recipient. The main session has a null `agentType`. Unnamed subagents of one type differ by `agentId`. Nothing runs for an unnamed subagent when it ends, and the refusal says so.
- **Nothing is lost on a bad queue** (`config/lib/outbox.sh`). A line that is not a JSON object moves to `<session id>.jsonl.bad`. When the hook can't write the queue, it lets the message through.
- **The refusal text must be true** for its sender. Change it with the events the installer registers.
- Tests: `config/lib/tests/{send-gate,outbox-flush,install-wake-gating}.test.sh`.

A PR that adds or renames a `config/hooks/*.sh` script, or makes a hook or a lib it sources use a new `$AW_STATE_DIR` path, runs `bash config/hooks/tests/hook-inventory.test.sh`: the script needs a row in `HookInventory.Scripts` and the path a row in `HookInventory.StatePaths` (sandbox spec §3.1).
