# Providers

Agentic Workflow supports four agent hosts: **Claude Code**, **Codex**, **Cursor** and **Antigravity** (`agy`).
One canonical core (skills, hook logic, MCP servers, judge) plus a thin adapter per
provider. Skill text names capabilities, not tools — see `skills/_shared/capabilities.md`.

## Observed on this machine (2026-09-28)

| | Claude Code | Codex | Cursor | Antigravity (2026-12-30) |
|---|---|---|---|---|
| CLI | `claude` 2.1.284 | `codex` 0.158.0 | `cursor-agent` 2026.09.02 | `agy` 1.6.7 |
| Headless run | `claude -p` | `codex exec` | `cursor-agent -p` | `agy -p` |
| User config | `~/.claude/settings.json` | `~/.codex/config.toml` | `~/.cursor/cli-config.json`, `~/.cursor/mcp.json` | `~/.gemini/config/` (`hooks.json`, `mcp_config.json`); `~/.gemini/settings.json` belongs to the Gemini CLI and is left alone |
| Skills dir (user) | `~/.claude/skills/<name>/SKILL.md` | `~/.codex/skills/` (toolkit installs here; Codex also reads `~/.agents/skills/`, left alone because Cursor-owned dirs live there) | `~/.cursor/skills/` (toolkit installs here); also reads `~/.claude/skills`, `~/.codex/skills`, `~/.grok/skills`, `~/.agents/skills`, dedup by name | `~/.gemini/config/skills/` (toolkit installs here; agy follows the symlinked skill dirs, checked with 1.6.7) |
| Custom agents | `~/.claude/agents/*.md` | `~/.codex/agents/<name>.toml` (`name`, `description`, `developer_instructions`; `model` omitted, Claude pin mapped to `model_reasoning_effort`) | `~/.cursor/agents/*.md` (real files; `model: fast\|inherit`, `readonly`) | `.agents/agents/` in a project; the toolkit installs none |
| Ask user | `AskUserQuestion` | `request_user_input` | `AskQuestion` | `ask_question` |
| Subagents | `Agent` | `spawn_agent` / `wait_agent` / `send_message` (feature `multi_agent` stable) | `Task` | `invoke_subagent` / `define_subagent` / `manage_subagents` / `send_message` |
| Hooks | `settings.json` `hooks` (PreToolUse, SessionStart, Stop, …); canonical scripts run directly | `~/.codex/hooks.json` via `adapters/codex.sh`; **trust required**: run `/hooks` in `codex` and trust the `aw:*` entries | `~/.cursor/hooks.json` (`beforeShellExecution`, `sessionStart`, `stop`, …) via `adapters/cursor.sh`; user hooks run from `~/.cursor/` (adapter cds to the workspace root); invalid hook JSON blocks (adapter always prints valid JSON) | `~/.gemini/config/hooks.json`, named hooks (`{"aw:<id>": {"PreToolUse": [...]}}`) via `adapters/antigravity.sh`; a PreToolUse hook that prints `{}` DENIES the tool, so the adapter always prints a decision; lever hooks not mapped yet |
| MCP register | `claude mcp add --scope user` | `codex mcp add` | jq merge into `~/.cursor/mcp.json` `mcpServers`; new servers may need `cursor-agent mcp enable <name>` | jq merge into `~/.gemini/config/mcp_config.json` `mcpServers` |
| MCP retire | `claude mcp remove --scope user`, and `--scope local` from each project directory in `~/.claude.json` that still exists and, inside a git repo, is the main repository's root (not a subdirectory or linked worktree) | `codex mcp remove` | jq delete from `~/.cursor/mcp.json` `mcpServers` | jq delete from `~/.gemini/config/mcp_config.json` `mcpServers` |
| Transcripts | `~/.claude/projects/<proj>/<session>.jsonl` | `~/.codex/sessions/YYYY/MM/DD/rollout-*.jsonl` | `~/.cursor/projects/<proj>/agent-transcripts/<id>/<id>.jsonl` | `~/.gemini/antigravity-cli/conversations/<id>.db`, a SQLite file with a WAL beside it (`docs/csharp/transcripts.md`) |
| Repo instructions | `CLAUDE.md`, `.claude/rules/*.md` (`paths:` frontmatter) | `AGENTS.md` (nested) | `AGENTS.md`, `.cursor/rules/*.mdc` (`globs:`, `alwaysApply:`) | `GEMINI.md` and `AGENTS.md` (both load, neither wins). Each file is cut at 24,000 bytes |

The Antigravity tool names, rule loading and limits come from the docs inside the `agy` 1.6.7 binary. One live prompt
showed that it lists a symlinked skill.

### AGENTS.md in a subfolder

| Host | What it loads |
|---|---|
| Claude Code | `CLAUDE.md` in the working folder and above it at the start, and one in a subfolder when it reads a file there. It doesn't read `AGENTS.md`, so each subfolder file needs a `CLAUDE.md` link beside it |
| Codex | `AGENTS.md` from the repo root down to the working folder, at the start. It doesn't load one below the working folder, so the root file lists them |
| Cursor | `AGENTS.md` in the project root and in subfolders, for work in that folder |
| Antigravity | `AGENTS.md` and `GEMINI.md` from the working folder up to the repo root |

`scripts/sync-rules.sh` makes the links. Its `--check` fails without one, and on a subfolder file over 3,072 bytes.

Rows marked with paths or event names should be re-verified against each provider's docs/CLI before
relying on them; record corrections here.

## Canonical layout

| Concern | Canonical | Emitted per provider |
|---------|-----------|----------------------|
| Skills | `skills/<name>/SKILL.md` | Symlinked into each installed provider's skills dir |
| Shared fragments | `skills/_shared/` via `$HOME/.agentic-workflow/toolkit` | — |
| Provider registry | `$HOME/.agentic-workflow/providers` (`<name> <skills-dir>` per line) | Written by `setup.sh` |
| Repo instructions | `AGENTS.md` | `CLAUDE.md` → symlink to `AGENTS.md` |
| Scoped rules | `.agents/rules/<name>.md` — the only copy (frontmatter `description`, `globs`, `paths` (same list), `alwaysApply`) | `.claude/rules` → dir symlink; `.cursor/rules/<name>.mdc` → per-file symlinks; Rules Index table in `AGENTS.md` (all via `scripts/sync-rules.sh`) |
| Reply voice | `config/voice/reply.md` (inline) + `reply-examples.md` (read on demand) | Claude: `aw:voice` block in `~/.claude/CLAUDE.md`. Codex: same block in `$CODEX_HOME/AGENTS.md`. Every provider: setup also writes the rendered copy `$AW_STATE_DIR/voice/reply.md`; Antigravity: same block in `~/.gemini/GEMINI.md` (`ANTIGRAVITY_RULES_FILE`). Cursor has no global rules file, so setup prints a note to paste that copy. Every skill reads the rendered copy through `skills/_preamble.md`. The name: `AW_USER_NAME`, else the name already in an installed copy, else the account's name. No uninstall: removing a provider leaves its `aw:voice` block in place |
| Shell rule | `config/shell-hygiene.md` (at most 600 bytes) | `aw:shell-hygiene` block in the same three files as the reply voice. Cursor: `~/.cursor/rules/aw-shell-hygiene.mdc`, next to `aw-gh-elevated.mdc` (`config/cursor/`), which tells it to run `gh`, `git push` and `git fetch` with full permissions on the first try. Undo: delete the block or the files |
| Hooks | `config/hooks/*.sh` (Claude protocol: JSON stdin, exit 2 = deny) | Claude: run directly. Codex/Cursor/Antigravity: `config/hooks/adapters/{codex,cursor,antigravity}.sh` (export `AW_PROVIDER`); mapping in `config/hooks/adapters/README.md` |
| Installer | `setup.sh --providers claude,codex,cursor,antigravity [--dry-run]` (default: detect installed CLIs) | `providers/<name>/install.sh` + `install-hooks.sh`; levers via `scripts/install-*.sh --provider <name>` (not Antigravity yet) |
| Judge | `src/Judge` (C#) | `claude-cli`, `codex-cli`, `cursor-cli` (+ `rules`, `jev`) |

## Notes

**Retired servers and packages.** On every run `setup.sh` removes the names in `AW_MCP_RETIRED` that aren't in
`AW_MCP_SERVERS` from each provider (the `MCP retire` row; dry-run only prints), and `aw_remove_retired_dir` deletes a
retired package's directory (`mcp-bridge/`) once everything left in it is ignored build output.

**AW_PROVIDER.** The Codex and Cursor hook adapters export `AW_PROVIDER=codex|cursor` so
canonical hooks, and the `judge` they call, know the host. Unset means Claude Code.

**Judge chain.** Agent CLIs come from `providers.agentClis` in `~/.agentic-workflow/judge/config.json`
if set. Otherwise the order is `claude-cli`, `codex-cli`, `cursor-cli`, with the `AW_PROVIDER` host
moved to the front. Only CLIs on `PATH` (`claude`, `codex`, `cursor-agent`) are used, and any one of
them is enough. Text classes run `jev` (unless disabled) → agent CLIs → `rules`. Image classes run
agent CLIs → `rules`.

```json
{ "providers": { "agentClis": ["codex-cli", "claude-cli"], "jev": false } }
```

Cursor's CLI is slow (~8–13s per call), so on Cursor-only machines text questions often time out
and fall through to `rules`.
