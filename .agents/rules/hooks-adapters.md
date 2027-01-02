---
description: Hook installation — aw-hook install, its packs, Codex trust, cost records
globs:
  - "config/hooks/**"
  - "config/settings.json"
  - "src/Hooks/**"
  - "providers/lib.sh"
paths:
  - "config/hooks/**"
  - "config/settings.json"
  - "src/Hooks/**"
  - "providers/lib.sh"
alwaysApply: false
---

# Hook Installation Rules

Every hook is a handler in the `aw-hook` program (`src/Hooks`, `docs/csharp/hooks.md`). There are no hook scripts and no adapters. Each agent's own hook file calls the program once per event, and the program reads that agent's payload and answers in its format. Protocol, exit codes and fail-open logging: `.agents/rules/hooks-protocol.md`.

## Who registers what

- `aw-hook install --provider <claude|codex|cursor|antigravity>[,...] [--packs <csv>] [--target-dir <dir>] [--dry-run] [--uninstall]` is the only writer of hook entries. `setup.sh`, `scripts/install-meta.sh` and `scripts/probe.sh` call it. Don't write a hook entry from bash.
- `src/Hooks/Aw.Hooks.Features/Install/HookPacks.cs` is the one table of which handler runs on which event of which agent, and which pack turns it on. `docs/csharp/hooks.md` shows it. A handler with no event on an agent is simply not in that agent's entries.
- An entry ends in `# aw:native` and names the absolute path `$AW_STATE_DIR/bin/cs/current/aw-hook`, so a new build changes the hooks without a new install. The installer changes only entries with an `aw:` tag or a path of an older install. A person's own hooks, their order and the comments in the file stay.
- An empty config file counts as a missing one. A file that isn't one JSON object is refused by name and stays as it was. A link stays a link.
- `--target-dir <dir>` installs into an agent's separate home and touches no other folder.

| Agent | Hook file | What to know |
|---|---|---|
| Claude Code | `~/.claude/settings.json` | An allow prints nothing |
| Codex | `~/.codex/hooks.json` | Runs only hooks you trusted: open `codex`, run `/hooks`, trust the `aw:*` entries. Trust is a hash of the event, matcher, command and timeout, keyed by position. So never move an entry, and change what a hook does in the program, not in its command. The installer says when a command changed. `sindri doctor` has the row `codex-hooks-trust` |
| Cursor | `~/.cursor/hooks.json` | Blocks the action when a hook returns invalid JSON, so the program always prints a decision. User hooks run from `~/.cursor/`; the program takes the folder from the payload |
| Antigravity | `~/.gemini/config/hooks.json` | Denies a tool when a PreToolUse hook prints nothing, so the program always prints a decision |

Tests: `tests/Aw.Hooks.Tests/Install`, and `bash src/Hooks/aot-smoke/run.sh` on the published program.

## Probe

`scripts/probe.sh on|off|status [--provider codex|cursor]` turns the `probe` pack on and off. `probe-log` appends the payload, redacted, to `~/.agentic-workflow/probe/<Event>.jsonl` (`probe/<provider>/` for Codex and Cursor). It prints nothing and exits 0. Its entry ends in `# aw:probe`.

## Hooks that only inform

- `prompt-sort` sorts the prompt with `judge prompt-sort` and ends after `AW_PROMPT_SORT_BUDGET_MS` (default 4000). Opt out of the install with `AW_NO_PROMPT_SORT=1`.
- `sindri-nudge` prints at most one line when the repo isn't onboarded in Sindri, within `AW_SINDRI_NUDGE_BUDGET_MS`. `sindri-tasks` names each waiting fix task once per session, within `AW_SINDRI_TASKS_BUDGET_MS`. Cursor can't add context to a prompt, so it has no `sindri-tasks`.
- `fleet-state` writes one state file per session for Sindri and no free text (`docs/hooks/fleet-state.md`). `./setup.sh --no-fleet` leaves it out, `AW_FLEET_DISABLE=1` turns it off for a session.
- `heavy-nudge` suggests `heavy` for a raw build or test command (`AW_HEAVY_NUDGE_DISABLE=1` turns it off).

## Hook cost records

Each handler call appends one line to `$AW_STATE_DIR/hook-costs/<session id>.jsonl`, never any payload text. Contract: `docs/hooks/hook-costs.md`. The budget skip applies only to the `advisory` list of `config/policy/hook-budgets.json`. Never put a handler that can deny on that list.

## Meta harness hooks (`/meta`)

`meta-stop-gate` (Stop) and `meta-outbox` (PostToolUse matcher `SendMessage`) are installed only by `scripts/install-meta.sh --provider claude` (`./setup.sh --with-meta`; Linux and macOS: aw-meta reads /proc on Linux and the system tools sysctl, vm_stat, ps and lsof on macOS, and any other OS gets AW-META-010 naming it), for Claude Code only: Codex and Cursor have no messages between sessions. Both exit 0 at once without `aw-meta` (`$AW_META_BIN`, default `$AW_STATE_DIR/bin/aw-meta`) and for every session except the one `aw-meta role-set` registered as the meta orchestrator (aw-meta decides that).

- `meta-stop-gate` runs `aw-meta stop-check --session <session_id> --transcript <transcript_path> [--hook-active]`, which reads new inbound messages from the transcript (they reach no hook any other way) and lists what the meta still owes. aw-meta exit 1 → the hook exits 2 with the list on stderr, so the meta can't go idle with a reply owed. It blocks even when `stop_hook_active` is set: aw-meta's own loop guard lets an unchanged list through after `AW_META_STOP_MAX` (default 3) re-blocks in one turn and logs an incident; its warning comes back with exit 0 and the hook shows it as a `systemMessage`. Any other aw-meta exit fails open (`meta-exit-<N>`).
- `meta-outbox` pipes the hook payload to `aw-meta outbox-record`, which closes the obligations a send answers. It always exits 0 and prints nothing.

The non-Claude lane hooks are installed user-wide by `scripts/install-meta.sh --provider codex|cursor` (`aw-hook install --packs meta`; Codex then needs the `/hooks` trust step):

- `meta-lane-gate` acts only when `AW_META_TEAM` and `AW_META_LANE` are set (`scripts/meta-lane.sh` sets them in a lane's environment); anything else exits 0 at once, as does `AW_JUDGE_CHILD`, a missing aw-meta, or a session that is not the lane's own agent: no `AW_META_LANE_PID` (which `scripts/meta-lane.sh` exports in every lane, with `AW_META_LANE_AGENT` and `AW_META_LANE_PROC`), a Claude lane, or a nested instance (a `codex exec` the agent started). Both lane hooks take the lane's agent root as the ancestor whose parent is the lane script, whatever it is called (the npm install of Codex is a node wrapper), and treat a second agent-named stretch below it as nested. UserPromptSubmit/sessionStart/postToolUse run `aw-meta lane-inbox` (Codex: plain stdout; Cursor: `additionalContext`). Stop pipes the text after the last `REPLY TO META:` line of `last_assistant_message` to `lane-reply --stdin`, (once per reply: a checksum in `lane-sessions/<lane>.replied`, cleared when new mail is delivered, by `lane-inbox` or by a `lane-stop-check` block showing a new owed list), then runs `lane-stop-check`: exit 1 → the hook exits 2 with the reason on stderr; every other exit passes (`lane-inbox-exit-<N>`, `lane-reply-exit-<N>`, `lane-stop-check-exit-<N>` are logged).
- `session-id-report` writes the `session_id` atomically (0600) to `lane-sessions/<lane>` for a lane, and to `$AW_SINDRI_HOME/launches/<launchId>.session-id` when `AW_SINDRI_LAUNCH` is set; otherwise exit 0 at once. Causes: `field-missing`, `id-invalid`, `lane-name-invalid`, `launch-id-invalid`, `write-failed`, plus the input causes.

Contract: `docs/csharp/meta.md`. Tests: `config/hooks/tests/meta-hooks.test.sh` (a stub aw-meta, for each agent) and `failopen.test.sh`.
