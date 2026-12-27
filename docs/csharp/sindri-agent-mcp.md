# Antigravity and MCP at launch

An agent's calls over MCP name its launch with the `X-Sindri-Launch` header. Claude Code and Codex get it from the `claude-config-file` and `codex-overrides` forms. Antigravity gets it from the `agy-plugin` form.

- The launch writes `<home>/launch/agy-<launchId>/`, owner only, with a plugin whose server is `sindri-launch`. It holds the repo and the launch id, and no secret.
- agy is started with `--add-dir <folder> --no-server`, so its own process reads the folder.
- An added server named like the person's global `sindri` gets no requests, so ours has its own name.
- A start that already has `--settings` (a step) also denies `mcp(sindri/*)` there.
- A start without `--settings`, such as `sindri open`, gets none, because the flag replaces the person's saved values (seen with Antigravity 1.6.4 for `trustedWorkspaces`). The same holds when the settings are a file path or unreadable.
- Where nothing is denied, the plain tools stay visible, and one line in the log says so.
- A sandboxed launch gets none of this.
- The folder goes when the launch ends, and the stale sweep removes what a crash left.
