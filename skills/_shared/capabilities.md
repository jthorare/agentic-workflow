# Capabilities (shared)

Canonical, provider-neutral vocabulary used by every skill. Skills name a **capability**; the agent
running the skill uses the tool its host provides. Every supported provider (Claude Code, Codex,
Cursor, Antigravity) has every capability below — use the right tool, never skip the step.
Referenced via: SHARED_DIR pattern (CD2).

## Capability map

| Capability | Claude Code | Codex | Cursor | Antigravity |
|------------|-------------|-------|--------| ------------- |
| **Ask the user** (structured question, 2–4 options) | `AskUserQuestion` | `request_user_input` | `AskQuestion` | `ask_question` |
| **Spawn a subagent** | `Agent` (`subagent_type`, `prompt`) | `spawn_agent`, then `wait_agent` | `Task` (`subagent_type`, `prompt`) | `invoke_subagent` (define a new type first with `define_subagent`) |
| **Dispatch in parallel** | N `Agent` calls in one message | N `spawn_agent` calls, then one `wait_agent` over all ids | N `Task` calls in one message | one `invoke_subagent` call with N entries |
| **Message a running agent** | `SendMessage` | `send_message` | `Task` resume / follow-up | `send_message` |
| **List agents** (other live sessions and their names) | `ListAgents` | — (no cross-session messaging) | — | — (`manage_subagents` lists only your own subagents) |
| **Watch in the background** (a long-running command whose output lines arrive as events) | `Monitor` | run it in a background shell and poll its output | run it in a background shell and poll its output | `run_command` in the background, then `manage_task` for its output |
| **Wait, then run again** (come back to a task after N minutes; default 5 min, cap 8 h, then a stop report) | `ScheduleWakeup` (a delay and the prompt to resume) or `Monitor` on a polling command | a bounded `sleep` loop in the shell: `sleep 300`, re-check, stop at the cap | a bounded `sleep` loop in the shell: `sleep 300`, re-check, stop at the cap | `schedule` (a one-time timer or a cron expression) |
| **Invoke another skill** | `Skill` tool (`skill: <name>`) | Mention `$<name>` or read `$TOOLKIT/skills/<name>/SKILL.md` and follow it | `/<name>` or read `$TOOLKIT/skills/<name>/SKILL.md` and follow it | `/<name>` or read `$TOOLKIT/skills/<name>/SKILL.md` and follow it |
| **Run shell** | `Bash` | `exec` / shell | `Shell` | `run_command` |
| **Run a command with long output** (a build, a test run, a log dump: keep the full output on disk, read a short summary) | `aw-run -- <command...>` through `Bash`, then `aw-run show <run folder> --lines A:B` or `--grep RE` for more | `aw-run -- <command...>` in the shell, then `aw-run show` | `aw-run -- <command...>` through `Shell`, then `aw-run show` | `aw-run -- <command...>` through `run_command`, then `aw-run show` |
| **Read / search files** | `Read`, `Grep`, `Glob` | shell (`rg`, `sed -n`) | `Read`, `Grep`, `Glob` | `view_file`, `grep_search`, `list_dir` |
| **Write / edit files** | `Write`, `Edit` | `apply_patch` | `Write`, `StrReplace` | `write_to_file`, `replace_file_content`, `multi_replace_file_content` |
| **Fetch a URL / search the web** | `WebFetch`, `WebSearch` | `web_search` | `WebFetch`, `WebSearch` | `read_url_content`, `search_web` |
| **Track todos** | `TaskCreate` / `TodoWrite` | `update_plan` | `TodoWrite` | `update_steps` |
| **Call an MCP tool** | `mcp__<server>__<tool>` | `<tool>` in the `mcp__<server>` namespace | `CallMcpTool` (`server`, `toolName`) | `call_mcp_tool` |
| **Repo instructions** | `CLAUDE.md` (imports `AGENTS.md`) + `.claude/rules/` | `AGENTS.md` (+ nested `AGENTS.md`) | `AGENTS.md` + `.cursor/rules/*.mdc` | `AGENTS.md` and `GEMINI.md`, from the working folder up to the repo root |

## Notation used in skill text

- **Ask the user:** bold phrase, followed by the question and options. Use the provider's structured
  question tool — do not ask in free text when the tool exists.
- **Spawn a subagent** / **Dispatch in parallel:** bold phrase. See `parallel-dispatch.md` for fan-out rules.
- A named custom agent (`qa-runner`, `lean-coder`, `lean-researcher`, `lean-reviewer`) comes from
  `setup.sh --install-agents`. When the host lacks it, spawn a general-purpose subagent whose brief starts with
  the body of `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/config/agents/<name>.md`.
- **Model tier:** `(tier: fast | default | strong)` after **Spawn a subagent** or on a parallel batch entry. See
  "Model tiers" below.
- **Invoke skill `<name>`:** bold phrase with the skill name.
- MCP tools are written `mcp: <server>/<tool>` (e.g. `mcp: serena/find_symbol`,
  `mcp: playwright/browser_navigate`). Resolve to the provider's MCP calling convention above.
- `allowed-tools` in SKILL.md frontmatter uses Claude Code tool names. Other providers ignore it; do
  not treat it as a list of tools to call.

## Model tiers

**Spawn a subagent** and **Dispatch in parallel** take an optional model tier. Skill text names the tier, never a
model id, so one skill runs on every host.

| Tier | Use it for |
|------|------------|
| `fast` | Narrow, bounded, checklist work: one review lens, a duplicate or standards scan, read-only exploration, triage of a short list |
| `default` | Everything else: normal implementation and general tasks. The subagent runs on the parent session's model |
| `strong` | Deep reasoning: verifying risky findings, adversarial review, a judgment that spans several packages |

No tier written means `default`.

| Host | `fast` | `default` | `strong` |
|------|--------|-----------|----------|
| Claude Code | `Agent` with `model: "haiku"` (or `"sonnet"` when the brief needs code judgment, such as a review lens) | omit `model` | `Agent` with `model: "opus"` |
| Codex | `spawn_agent` with a low `model_reasoning_effort`, when the host exposes it | inherit | `spawn_agent` with a high `model_reasoning_effort`, when the host exposes it |
| Cursor | `Task` with `model: fast`, when supported | `model: inherit` | inherit |
| Antigravity | `invoke_subagent` with `Model: flash` | `Model: inherit` | `invoke_subagent` with `Model: pro` |

**Fallback.** A host that can't pick a model per subagent runs the subagent on the default model. Never fail, skip or
serialize a dispatch because the host ignores the tier. A named custom agent (`lean-researcher`, `lean-coder`) keeps
the model its own file pins. A tier in skill text overrides that pin only on a host that takes a per-call model.

## Stable paths

| Variable | Value | Purpose |
|----------|-------|---------|
| `TOOLKIT` | `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}` | Symlink to the toolkit repo root, created by `setup.sh` |
| `SHARED_DIR` | `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared` | Shared skill fragments — never resolve through a provider's skills dir |
| Provider registry | `$HOME/.agentic-workflow/providers` | One line per installed provider: `<name> <skills-dir>` |
