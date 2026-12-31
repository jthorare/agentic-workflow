---
description: MCP servers and where each one comes from (setup registers serena with every provider; the rest are a plugin, opt-in or by hand)
globs: []
alwaysApply: true
---

# MCP Servers

`setup.sh` registers one server with every installed provider: `serena`. Under `--with-ios` on macOS it also registers
`xcodebuildmcp`. The other servers in the table below are not registered by setup; "How each server is installed" says
where each one comes from. A server that setup registers lands here:

| Provider | Registration |
|----------|--------------|
| Claude Code | `claude mcp add --scope user` |
| Codex | `codex mcp add` (writes `~/.codex/config.toml`) |
| Cursor | `mcpServers` in `~/.cursor/mcp.json` |
| Antigravity | `mcpServers` in `~/.gemini/config/mcp_config.json` |

Skill text refers to MCP tools as `mcp: <server>/<tool>`; map that to your host's calling convention via `skills/_shared/capabilities.md`.

| Server | Purpose | Use instead of |
|--------|---------|----------------|
| `serena` | LSP symbol navigation — find definitions, usages, call hierarchy | File search + read for code structure questions |
| `context7` | Up-to-date library/framework documentation | Guessing API shapes from training data |
| `playwright` | Browser automation — click, fill, screenshot, DOM inspection | Manual browser testing |
| `github` | GitHub API — PRs, issues, releases, comments. Opt-in: `setup.sh` does not register it with any provider. On Claude Code it came from the `github` plugin, which setup no longer installs (`./setup.sh --prune-plugins` removes it). No skill needs it: skills call the `gh` CLI | `gh` CLI for read operations, where you registered it yourself |
| `design-comparison` | Visual diff between implementation and design reference | Manual screenshot comparison |
| `xcodebuildmcp` | iOS Simulator control — build, launch, snapshot_ui, screenshot, tap, swipe. Opt-in: `./setup.sh --with-ios` registers it on macOS, and a run without the flag removes it | Manual iOS testing |

### How each server is installed

Check a box with `./setup.sh --providers claude,codex,cursor,antigravity --dry-run`. It writes nothing and prints
a line that starts `MCP registered:` and names only `serena` on a default run.

| Server | Installed by | Where that is decided |
|--------|--------------|-----------------------|
| `serena` | Setup, on every provider | `aw_set_mcp_catalog` in `providers/lib.sh` builds `AW_MCP_SERVERS`, and `setup.sh` calls it before the provider installers run |
| `xcodebuildmcp` | Opt-in: `./setup.sh --with-ios` or `--with-all`, on macOS only, then on every provider. A run without the flag removes it | The same function adds it when the `ios` pack is on and `uname` prints `Darwin`. With the pack off it puts the name in `AW_MCP_RETIRED`. The pinned version is `XCODEBUILDMCP_VERSION` in `setup.sh` (`config/mcp.json` holds the same pin) |
| `playwright` | Claude plugin that setup installs, on Claude Code only. On Codex, Cursor and Antigravity: by hand | `AW_CLAUDE_PLUGINS` in `providers/claude/install.sh` names `playwright@claude-plugins-official`. No other provider installer names it |
| `context7` | By hand, on every provider | Nothing in `setup.sh` or `providers/` names it |
| `design-comparison` | By hand, on every provider | Nothing in `setup.sh` or `providers/` names it |

`github` is not registered by setup on any provider. Install it by hand if you want it.

A skill names the servers it can't run without in the `mcp:` list of its `requires.yaml`. A server the skill uses only
when it is there goes in a comment of that file, not in the list.

### headroom is a proxy, not an MCP server

`headroom` is not registered anywhere (it stays in `AW_MCP_RETIRED` in `aw_set_mcp_catalog`, `providers/lib.sh`, so a leftover `headroom mcp serve` entry is
removed). It comes back only as the `aw-headroom claude|codex` launcher (`scripts/install-headroom.sh`), a loopback proxy chained in
front of the tool's own upstream.

### executor (opt-in)

`./setup.sh --with-executor` installs the pinned [Executor](https://executor.sh) program and registers the stdio server `executor` (`aw-executor mcp`) with all four providers: six tools (`search`, `describe`, `call`, `execute`, `resume`, `skills`) over every service you connect to it. No provider config holds a key. `--no-executor` removes it. A plain setup run leaves it alone. See `docs/csharp/executor.md`.

### Per-repo servers

Not registered by `setup.sh`, and absent from most sessions.

| Server | Purpose | Registration |
|--------|---------|--------------|
| `sindri` | Sindri's `sindri_*` tools (status, queue, item, timeline, pending decisions, job, `sindri_request`) and the `context_*` tools, served by the local Sindri process at `/sindri/mcp`; text in results is fenced as untrusted | Registered by the owner running `sindri mcp register --apply --providers all` (a bare `sindri` prints that command once the control plane's port is known) in a work repo, per repo where the provider allows: Claude Code `claude mcp add --scope local`, Cursor the checkout's `.cursor/mcp.json`, Codex the checkout's `.codex/config.toml` (plus a `projects."<checkout>".trust_level = "trusted"` row in the user's Codex config, never overwriting another level); each with an `X-Sindri-Repo` header. Idempotent, re-registered when the port changes. **(SO-22)** Sindri also registers itself, as `service:setup`, in each repo of the live profile once the profile names the repo; on a box whose profile pre-dates that feature, only after the owner presses "Turn on for your repos" (`setup.consent.given`); that run skips the Codex trust row and is turned off by the profile key `setup.mcp: off` or `AW_SINDRI_APP_NO_MCP=1` (setup-once spec §5.4). Never by `setup.sh` or a provider installer. `sindri doctor` warns on a user-wide entry |

## When to use Serena vs search/read

| Task | Tool |
|------|------|
| Where is function/class X defined? | `serena: find_symbol` |
| What calls function X? | `serena: get_symbol_usages` |
| What does this file export? | `serena: get_document_symbols` |
| Navigate to a type definition | `serena: find_symbol` |
| Search for a string, log message, or config value | Search files (`rg` / Grep) |
| Read full file context | Read file |

## When to use XcodeBuildMCP

| Task | Tool |
|------|------|
| Check what's on screen (structural) | `xcodebuildmcp: snapshot_ui` |
| Check layout/visual appearance | `xcodebuildmcp: screenshot` |
| Tap a button or UI element | `xcodebuildmcp: tap` |
| Swipe / scroll | `xcodebuildmcp: swipe` |
| List available simulators | `xcodebuildmcp: list_sims` |
| Launch app on simulator | `xcodebuildmcp: launch_app_sim` |

Use `snapshot_ui` by default — it returns a structured view hierarchy that's faster and cheaper to parse than screenshots. Only use `screenshot` (via `/verify-ios --visual` or `/design-verify-ios`) when pixel-level visual inspection is needed.

Serena requires `.serena/project.yml` in the repo root. Run `/bootstrap` on any repo that
lacks it — the skill detects languages and writes the config automatically.
