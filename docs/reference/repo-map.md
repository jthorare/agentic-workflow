# Repo map

The tech stack, how the C# build came about, and what each folder holds. `AGENTS.md` carries the short form.

## Tech Stack

| Layer | Technology |
|-------|------------|
| LSP (Serena) | Docker (Dockerized Serena MCP server via `scripts/serena-docker`) |
| Node | Setup prerequisite only (`.nvmrc`): `dembrandt` and `xcodebuildmcp` through `npx`, and Ajv for the schema checkers in `scripts/package.json`. No toolkit package is built with it |

**The installed build is C#.** The toolkit moved to C# in one switch (spec `docs/superpowers/specs/2026-10-23-cutover-design.md`; earlier design `2026-10-09-agent-readiness-design.md` §4a–§4e). `scripts/install-cs.sh` (run by `setup.sh`) publishes the binaries `sindri`, `sindri-ui`, `judge`, `aw-packets`, `bugfix-state`, `ui-evidence`, `aw-readiness` and `aw-hook` into `$AW_STATE_DIR/bin/cs/<stamp>/` and links wrappers into `~/.local/bin` (`aw-hook` is symlinked directly without a bash wrapper); `aw-meta` stays opt-in through `./setup.sh --with-meta` (`scripts/install-meta.sh`; Linux and macOS, any other OS fails the install loudly; `docs/csharp/meta.md` "OS support"). There is no Node-built toolkit package, no `scorer` and no TS `sindri`; `scripts/cutover-clean-ts.sh` removes what an older install left. Node stays a setup prerequisite for `dembrandt`, `xcodebuildmcp` and the schema checkers only. Sindri is a C# **application** (control plane, workflow engine, context retrieval engine; factory addendum §17.29, decision Q7; overview in `docs/sindri/README.md`), and the finished tool ports are its blocks. The C# code is a **reimplementation in idiomatic C#, not a translation** (type-driven JSON through `AwJson`; contracts defined by the C# tests; `.agents/rules/csharp-architecture.md` "Porting old TypeScript behavior" for any future port). No TS state is migrated. The **hook contract** stays frozen: only what the bash hooks and statusline read (the commands and arguments they call, the JSON fields they `jq`, the exit codes and stderr prefixes they branch on, and the files they write, such as `judge/sessions`, `judge/outbox` and `judge/teammate-names.jsonl`; spec §4c), checked in CI by running the real hook scripts against the C# binaries. `aw-readiness`, `aw-packets` and `aw-meta` write only under `readiness/`, `packets/` and `meta/` (`aw-meta` also appends to its team's running log, and its gate and merge commands act on the team's checkout and PRs: `git fetch`, a gate worktree, the configured gate steps, `gh pr merge`, and removing finished worktrees with `git worktree remove` on merge, close and sweep triggers, never by age and never forced; macOS reads memory, swap and the process table through `sysctl`, `vm_stat`, `ps` and `lsof` where Linux reads `/proc`, and a figure a macOS tool can't read is `AW-META-010` "unavailable on macOS", never a guess; owner, 2026-10-14; macOS 2026-10-17). `setup.sh` no longer runs Onyx; `--no-onyx` is accepted and does nothing. `--with-sindri` is accepted and does nothing: the C# Sindri is always installed.

| Layer | Technology |
|-------|------------|
| Runtime | .NET 10 (LTS), SDK pinned in `global.json`; NativeAOT for hook and CLI entry points. The Sindri host is framework-dependent (its Temporal worker can't be trimmed; README X54) |
| Language | C# (latest), nullable on, warnings as errors |
| HTTP (an http host) | ASP.NET Core minimal APIs (`CreateSlimBuilder`), loopback only |
| UI (the Sindri app) | [Avalonia UI](https://avaloniaui.net/) (MIT core only, no paid add-ons), MVVM with compiled bindings; a client of Sindri's HTTP API with no logic of its own. Desktop (macOS, Linux, Windows) first; iOS, Android and browser heads later from the same views. Spec §4a "UI" |
| Database | `Microsoft.Data.Sqlite` with its bundled `e_sqlite3` (shipped beside each AOT tool), new C# schemas, WAL mode |
| MCP | Official MCP C# SDK (approved in the AOT spike; no package uses it since the bridge was retired) |
| Workflow engine (Sindri) | [Temporal](https://temporal.io) through the `Temporalio` .NET SDK (pinned, nuget.org): a local `temporal server start-dev` on loopback with its own SQLite file under `$AW_SINDRI_HOME`, started by `sindri serve`; one `GraphWorkflow` walks each run of a workflow graph (the recipe `RecipeWorkflow` is being retired, issue 2258); every transition is mirrored into the ledger (engine spec §0, §5; decision Q8, 2026-10-11) |
| JSON | System.Text.Json, one source-generated context per package |
| Logging | `Aw.Kernel.Telemetry`: JSON lines on stderr (`AW_LOG_LEVEL`), OpenTelemetry spans and metrics, exporting off by default, scrubbed by `Aw.Redaction` |
| Analyzers | NetAnalyzers, Meziantou, Roslynator, BannedApiAnalyzers, PublicApiAnalyzers (only projects with `AwTrackPublicApi=true`) (one owner per rule, `.editorconfig`) |
| Test | xUnit v3 on Microsoft.Testing.Platform (decided, R7), lanes `unit` / `integration` / `heavy` |
| Packages | Central Package Management (`Directory.Packages.props`), locked restore, nuget.org only (`nuget.config`) |

## Directory Structure

```
agentic-workflow/
├── skills/        # 62 provider-neutral skills (linked into each provider's skills dir by pack: providers/skill-packs.sh; retired verify-*/design-verify-*/ui-before-after migrated to verify-app/design-verify/ui-evidence)
├── bootstrap/     # /bootstrap skill — repo documentation generator
├── config/        # Settings, MCP config, statusline, safety hooks, heavy-nudge PreToolUse hook, sindri-nudge SessionStart hook, sindri-tasks UserPromptSubmit hook, meta Stop/outbox hooks, non-Claude lane hooks (meta-lane-gate, session-id-report), the default-on aw:fleet session-state hook for all four providers (fleet-state, `--no-fleet` skips it), the reply voice (`voice/`, inlined into each provider's global instructions) (+ hooks/adapters/ per provider)
├── providers/     # Per-provider installers (claude, codex, cursor, antigravity)
├── context/       # Pinned external deployments: code-index.lock (graphify, Ollama model), graphify.pin
├── planning/      # Project documentation
├── src/           # C# build: Aw.Kernel (+ .Data, .Telemetry), Redaction, Aw.Analyzers, the tool ports (Packets, Readiness, BugFix; Judge, Evidence), Hooks (Tier-3 NativeAOT `aw-hook` unified 4-provider hook runtime), UiDriver (the generic Avalonia UI driver and `aw-ui-driver`), Meta (aw-meta, the /meta harness), Toolkit (the `Aw.Sindri.Toolkit` SDK that /new-toolkit toolkits reference; packed by install-cs.sh, never referenced by Sindri), Forge (the forge port with GitHub and file adapters), CodeIndex (the Sindri code index block: symbols, callers and callees per repo; library only) and later the new Sindri app — each Core · Features · Infrastructure · Host
├── evals/         # Skill evals (#1107): evals/<skill>/{routing,behaviour}/<case>, fixture.sh, graders/_selftest, status.md; _lib, mocks, plugin, stubs (gh, curl, git); run by scripts/skill-evals.sh, rule in .agents/rules/skills.md
├── tests/         # C# tests: Aw.<Pkg>.Tests (by feature), Aw.<Pkg>.Testing (fakes, builders, contract bases), Aw.Architecture.Tests
├── global.json · AgenticWorkflow.slnx · Directory.Build.props · Directory.Build.targets · Directory.Packages.props · nuget.config · .editorconfig · CodeMetricsConfig.txt · BannedSymbols.txt
├── .agents/rules/ # Glob-scoped domain rules (.claude/rules and .cursor/rules link here)
├── .serena/       # Serena LSP project configuration
├── scripts/       # Utility scripts (sync-rules.sh, check-deps.mjs, serena-docker, probe.sh, install-cs.sh, cutover-clean-ts.sh)
├── schemas/       # JSON Schemas for repo config (deps.schema.json, rule-record.schema.json) and the parsed design doc (library/, docs/conventions/design-docs.md)
├── rules/         # Rule records (factory addendum §17.6): rules/engineering/csharp/*.yaml, one per §4b rule
├── deps.yaml      # Declared package graph: tiers and every project/compose/cli/db/file edge (spec §4b.1a)
└── setup.sh       # One-command setup for every installed provider
```
