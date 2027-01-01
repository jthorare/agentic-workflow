# MCP Server Setup and Serena C# Container

`setup.sh` registers `serena` with every installed provider. On macOS with `--with-ios` or `--with-all`, it also registers `xcodebuildmcp`. Other MCP servers come from plugins, opt-in flags, or manual setup.

## Provider registration locations

| Provider | Registration |
|----------|--------------|
| Claude Code | `claude mcp add --scope user` |
| Codex | `codex mcp add` (writes `~/.codex/config.toml`) |
| Cursor | `mcpServers` in `~/.cursor/mcp.json` |
| Antigravity | `mcpServers` in `~/.gemini/config/mcp_config.json` |

## Where each server comes from

Run `./setup.sh --providers claude,codex,cursor,antigravity --dry-run` to inspect a box without writing files. A default run prints `MCP registered:` with only `serena`.

| Server | Installed by | Source of truth |
|--------|--------------|-----------------|
| `serena` | `setup.sh`, on every provider | `aw_set_mcp_catalog` in `providers/lib.sh` builds `AW_MCP_SERVERS` before provider installers run |
| `xcodebuildmcp` | Opt-in: `./setup.sh --with-ios` or `--with-all` on macOS only; a run without the flag removes it | `aw_set_mcp_catalog` adds it when the `ios` pack is active on `Darwin`, and puts it in `AW_MCP_RETIRED` otherwise; `XCODEBUILDMCP_VERSION` in `setup.sh` and `config/mcp.json` pin the version |
| `playwright` | Claude plugin on Claude Code only; manual on Codex, Cursor, and Antigravity | `AW_CLAUDE_PLUGINS` in `providers/claude/install.sh` lists `playwright@claude-plugins-official` |
| `context7` | Manual, on every provider | Not registered by `setup.sh` or `providers/` |
| `design-comparison` | Manual, on every provider | Not registered by `setup.sh` or `providers/` |
| `github` | Manual, on every provider | Not registered by `setup.sh`; `./setup.sh --prune-plugins` removes the old Claude plugin; skills call `gh` CLI |

A skill lists required MCP servers under `mcp:` in its `requires.yaml`. Optional servers stay in a comment in that file.

## Headroom and executor

`headroom` is a loopback proxy, not an MCP server. `aw_set_mcp_catalog` keeps `headroom` in `AW_MCP_RETIRED` so setup removes stale `headroom mcp serve` entries. Launch it through `aw-headroom claude|codex` (`scripts/install-headroom.sh`).

`./setup.sh --with-executor` installs the pinned [Executor](https://executor.sh) program and registers the stdio server `executor` (`aw-executor mcp`) with all four providers. It has six tools (`search`, `describe`, `call`, `execute`, `resume`, `skills`) over every service you connect to it. No provider config holds a key. `--no-executor` removes it. A plain setup run does not turn it on or off. See `docs/csharp/executor.md`.

## Per-repo Sindri MCP server

`setup.sh` never registers `sindri`. Register it per repo with `sindri mcp register --apply --providers all` once the control plane is running:

- Claude Code: `claude mcp add --scope local`
- Cursor: `.cursor/mcp.json` in the checkout
- Codex: `.codex/config.toml` in the checkout plus a `projects."<checkout>".trust_level = "trusted"` row in user Codex config

Each registration sends an `X-Sindri-Repo` header and updates cleanly if the port changes. `service:setup` also registers `sindri` in profiled repos after owner consent (`setup.consent.given`), skipping the Codex trust row. Set `setup.mcp: off` in the profile or `AW_SINDRI_APP_NO_MCP=1` to turn it off. `sindri doctor` warns on user-wide `sindri` entries.

## Serena Docker images and C# LSP build

First-time setup builds two local images from digest-pinned bases:

1. `serena-local:v2` from `Dockerfile.serena` (~5 min): digest-pinned `ghcr.io/oraios/serena`, TypeScript, and Python language servers.
2. `serena-local:v2-csharp` from `Dockerfile.serena-csharp` (~15 min one-time): multi-stage copy from digest-pinned `mcr.microsoft.com/dotnet/sdk:10.0.403` (matching `global.json`), pinned `csharp-ls` (`CSHARP_LS_VERSION=0.28.0`), and Serena's SHA-256-verified Roslyn language server pre-baked into `/workspaces/serena/config` for `--network=none`, with no `curl`-pipe-`sh` script.

`scripts/serena-docker` selects `serena-local:v2-csharp` when `.serena/project.yml` declares block-sequence `- csharp` (bumping `BASE_VERSION="v2"` automatically rebuilds stale `latest` caches on `./setup.sh`). Use YAML block-sequence format (`language_servers:\n  - csharp`), not inline `[csharp]`.

## Container hardening and Roslyn RSS limits

`scripts/serena-docker` isolates and hardens every container run:

- **Per-worktree name:** `serena-<repo>-<8-char-sha256-of-path>` prevents sibling worktrees from colliding.
- **Concurrent cap:** `MAX_CONTAINERS=4` stops runaway multi-worktree memory growth.
- **Idle stop:** a container that got no request for `AW_SERENA_IDLE_SECONDS` (default 900, `0` turns it off) is stopped, which gives its memory back. The agent's MCP connection stays open, and its next Serena call starts a new container. That call takes longer, because Serena and its language server start again. While 4 other containers run, the call gets an error that says so and can be tried again. This needs `perl`; without it, a container runs until its session ends.
- **Read-only mounts:** mounts the repository and `.serena/project.yml` with `:ro`; mounts only `.serena/{cache,logs,memory,memories}` writable.
- **Sandbox flags:** `--cap-drop=ALL`, `--cap-add=DAC_OVERRIDE`, `--cap-add=DAC_READ_SEARCH` (for Linux host-UID bind mounts while `:ro` enforces immutability), `--security-opt=no-new-privileges`, and `--network=none`.
- **Resource limits:** `--memory=4g` and `--cpus=2` per container.

In this 1.6M-LOC C# solution (`AgenticWorkflow.slnx`), Roslyn (`Microsoft.CodeAnalysis.LanguageServer`) measured 1.22 GiB peak RSS during symbol lookup and reference resolution under `--memory=4g` and `--network=none`. Run `scripts/check-serena-config.sh` to verify `.serena/project.yml` and `.agents/rules/mcp-servers.md` parity locally.
