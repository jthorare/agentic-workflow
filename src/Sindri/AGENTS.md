# Sindri

The control plane: the `sindri` command line, its server, the ledger, the workflow engine's adapter and the app. The root `AGENTS.md` still applies.

| Project | Holds |
|---|---|
| `Aw.Sindri.Contracts` | What goes over the wire: records, route and error-code constants, no logic |
| `Aw.Sindri.Core` | Domain types, ports, errors, the graph spec |
| `Aw.Sindri.Features` | One folder per use case |
| `Aw.Sindri.Infrastructure` | SQLite, git, agent launch, sandbox adapters |
| `Aw.Sindri.Workflows` | The Temporal worker, the only project that uses `Temporalio` |
| `Aw.Sindri.Client` | What both programs use: the API client and its caller headers, the start of `serve`, the endpoint, token and profile files |
| `Aw.Sindri.Cli` | `sindri` (NativeAOT): the commands that only call the API, `scrub`, `gateway stdio`. `Commands/CliRoutes.cs` says where each command runs |
| `Aw.Sindri.Host` | `sindri-server`: composition, endpoints, the MCP server, and the commands that need the server's own code (`sindri` hands those over) |
| `Aw.Sindri.CodeRunner` | The process a Code node runs in |
| `Aw.Sindri.Ui*` | The app: see `Aw.Sindri.Ui/AGENTS.md` |

## Before you edit

- Pick the page in `docs/csharp/sindri/` for the app shell and API (`cli-core.md`, `api-core.md`, `boards-and-scheduler.md` and others). Read `docs/csharp/sindri-graph.md` for workflows and `docs/csharp/sindri-launcher.md` for agent launches. Search those two by heading: they are long.
- Workflow code follows the Temporal rules in `.agents/rules/csharp-types-errors.md`. `ARCH-WF-001` checks them.
- A new command that only calls the API goes in `Aw.Sindri.Cli/Commands/`. Its answer types go in `CliJsonContext`, or in the contracts' JSON contexts.
- Sindri reaches other packages through their `Core`. A new edge is a reviewed change to `deps.yaml`.

## When you change

- **An error code**: add its row to `docs/sindri/errors.md` (`scripts/check-error-codes.sh`).
- **`ViewSchema.Version`**: raise it above the number on main (`scripts/check-view-version.sh`).
- **An environment variable**: add it to `docs/reference/env-vars/sindri.env`, or to `.env.example` when people set it (`scripts/check-env-example.sh`).
- **An API answer**: write the golden files with `AW_GOLDEN_UPDATE=1` (`.agents/rules/csharp-testing.md`).

## Tests

```bash
heavy --light dotnet test --project tests/Aw.Sindri.Tests --filter-class <Class>
heavy --light dotnet test --project tests/Aw.Sindri.Engine.Tests   # real Temporal servers
```

Never test against your own Sindri: use a scratch `AW_SINDRI_HOME` and a free `AW_SINDRI_PORT`.
