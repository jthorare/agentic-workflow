# Antigravity and MCP at launch

An agent's calls over MCP name its launch with the `X-Sindri-Launch` header. Claude Code and Codex get it from the `claude-config-file` and `codex-overrides` forms. Antigravity gets it from the `agy-plugin` form.

- The launch writes `<home>/launch/agy-<launchId>/`, owner only, with a plugin whose server is `sindri-launch`. It holds the repo and the launch id, and no secret.
- agy is started with `--add-dir <folder> --no-server`, so its own process reads the folder.
- The launch denies `mcp(sindri/*)` through `--settings`. An added server named like the person's global `sindri` gets no requests, so ours has its own name.
- When `--settings` is a file path or unreadable, it stays as it is. The plain server is then not denied, and one line in the log says so.
- A sandboxed launch gets none of this.
- The folder goes when the launch ends, and the stale sweep removes what a crash left.
