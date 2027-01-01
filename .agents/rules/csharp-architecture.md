---
description: C# packages — shape, dependency direction, deps.yaml, the UI package, new code
globs:
  - "src/**"
  - "**/*.slnx"
  - "deps.yaml"
  - "schemas/deps.schema.json"
paths:
  - "src/**"
  - "**/*.slnx"
  - "deps.yaml"
  - "schemas/deps.schema.json"
alwaysApply: false
---

# C# Architecture Rules

The toolkit is C# on .NET 10. Spec `docs/superpowers/specs/2026-10-09-agent-readiness-design.md` §4b is the source of truth for every number in the C# rules. What is installed and which state directory each tool writes: `docs/reference/repo-map.md`.

The C# rules are four files: `csharp-architecture.md` (packages, dependency graph, adding code), `csharp-types-errors.md` (request flow, types, errors, JSON, style), `csharp-aot-di.md` (dependency injection, seams, build settings, AOT, logging) and `csharp-testing.md`.

Each rule names the check that enforces it. "Gap — R1b" means the check doesn't exist yet: follow the rule by hand and don't add new violations.

The **hook contract** is frozen (spec §4c; the `deps.yaml` Hooks and Statusline edges): the commands and arguments the bash hooks and the statusline call, the JSON fields they `jq`, the exit codes and stderr prefixes they branch on, and the files they write, such as `judge/sessions`, `judge/outbox` and `judge/teammate-names.jsonl`. CI runs the real hook scripts against the C# binaries. The rest of each command is the package's own design, defined by its tests.

## Package shape (§4b.1)

```
Host ──► Features ──► Core ◄── Infrastructure
```

| Project | Holds | May reference |
|---|---|---|
| `Aw.<Pkg>.Core` | Domain types, typed ids, value objects, pure logic, **port interfaces**, errors | `Aw.Kernel` (+ `Microsoft.Extensions.DependencyInjection.Abstractions` for its `Add…()` method, and Vogen for its typed ids) |
| `Aw.<Pkg>.Features` | One folder per use case (slice): request/response records, service, validator | `Core`, `Aw.Kernel`, other packages' `Core` |
| `Aw.<Pkg>.Infrastructure` | Repositories over SQL, adapters (git, containers, model CLIs, HTTP), migrations, its own settings (internal, read from the environment `Composition` passes) | `Core`, `Aw.Kernel`, `Aw.Kernel.Data`, and other tier-0 packages (e.g. `Redaction`) through a declared `deps.yaml` edge |
| `Aw.<Pkg>.Host` | Composition root: minimal API app or CLI `Main`, the endpoints and CLI commands (one per slice), `Compose` (which passes the environment to `Add…Infrastructure`), the JSON context | everything in the package, plus `Aw.Kernel.Telemetry` and the tier-0 and lower-tier `Core`s it composes |

A package under ~1,500 lines may use two projects, `Core` and `App`, with the same direction; split into four past the threshold.

A **toolkit** (`/new-toolkit`) is not a package of this repo: it lives outside it (default `$AW_SINDRI_HOME/toolkits/<name>/`), has no `deps.yaml` node, solution entry or architecture-test registration, and none of the rules in this section apply to it. It carries its own build rails and references the SDK `Aw.Sindri.Toolkit` (`src/Toolkit`, a repo package that Sindri itself never references; Sindri talks to a toolkit over MCP stdio).

| Rule | Check |
|---|---|
| Dependency direction above | Project references (the build fails) + ArchUnitNET in `tests/Aw.Architecture.Tests`: `ARCH-DIR-001` (Core depends on nothing else in its package), `ARCH-DIR-002` (Features: Core and Features only), `ARCH-DIR-003` (Infrastructure: Core and Infrastructure only), `ARCH-DIR-004` (another package only through its Core; the one carve-out is a Host's use of a `compose` target, which `ARCH-COMPOSE-001` judges instead: only the target's public static `Add…()` registration methods in its Features and Infrastructure), `ARCH-DIR-005` (Core and Features use `Aw.Kernel` and no other tier-0 package; the tier-0 list is checked against `deps.yaml`); `ARCH-PLACE-001` (every type of a Core, Features or Infrastructure project sits in that project's layer namespace: not the bare root, an unknown folder, another layer's namespace or one outside the root; in a Host or App project anything outside the root counts as Host) |
| `Core` has no I/O: no `System.IO`, `System.Net`, `Microsoft.Data.*`, `System.Diagnostics.Process`, `Console`, `DateTime.Now/UtcNow`, `DateTimeOffset.Now/UtcNow`, `Guid.NewGuid` — use `TimeProvider` and `IIdGenerator` ports | `BannedSymbols.txt` → `RS0030` (BannedApiAnalyzers, wired for `*.Core` in `Directory.Build.props`; another project opts in with `AwBannedSymbols=true`, as `Aw.Kernel` does) |
| A slice never references another slice's types; the second use moves the logic into `Core` | ArchUnitNET `ARCH-SLICE-001` (both shapes); `Aw.Analyzers` fast check `AW1003` (a type, attributes included, named from another `Features.<Slice>` namespace of the same assembly) |
| `Infrastructure` row/DTO types are `internal`; repositories return `Core` types | ArchUnitNET `ARCH-INFRA-001` (only the `*ServiceCollectionExtensions` registration class is public in Infrastructure); `ARCH-DIR-001` keeps Infrastructure types out of Core signatures |
| External technology sits behind ports (Seams in `csharp-aot-di.md`): no technology package or type (`Microsoft.Data.*`, `Aw.Kernel.Data`, `SQLitePCLRaw`, `Npgsql`, cache and queue clients, `System.Net.Http`, `System.Diagnostics.Process`, file I/O) in `Core` or `Features`; `Host` uses `Infrastructure` types only in `Composition`. In the small shape the rule applies by namespace: `Aw.<Pkg>.App.Features.*` and `Commands` use no technology type, and only `Composition` uses `Aw.<Pkg>.App.Infrastructure.*` | `Core`: `BannedSymbols.txt` → `RS0030` bans the BCL's I/O (`N:System.IO`, `N:System.Net` (so `System.Net.Http`), `N:Microsoft.Data`, `T:System.Diagnostics.Process`, `T:System.Console`, `T:System.Environment` whole) plus the clock and random-id APIs; `Aw.Kernel.Data`, `SQLitePCL`, `Npgsql` and cache or queue client packages aren't in that list. ArchUnitNET covers all of them by namespace in both shapes: `ARCH-PORT-001` (no technology type in `Core`, `Features` or the small shape's `App.Features` and `App.Commands`; the list is `tests/Aw.Architecture.Tests/Rules/Technology.cs`; in `Features` and `App.Commands` it also counts every `System.Environment` member that reads the host, all but pure ones such as `NewLine` and `ProcessorCount`; Core already bans the whole type) and `ARCH-PORT-002` (only `Composition` uses `Infrastructure`: the rest of `Host` and the small shape's `App` and `App.Commands` don't). ArchUnitNET doesn't see the body of a top-level-statement `Program` (`<Main>$`), so `Program` stays the scaffold's two calls (`Composition.Compose`, the command table) and review checks it |
| Packages reference other packages only through their `Core` public surface (the reference sits in `Features` (`App` in the small shape) or `Host`) or a CLI/HTTP contract | `node scripts/check-deps.mjs` against `deps.yaml` |
| No namespace cycles inside a project | ArchUnitNET `ARCH-CYCLE-001` (namespace graph per assembly) |
| No `Common`, `Shared`, `Utils`, `Helpers` project or namespace | ArchUnitNET `ARCH-NAME-001` (every registered namespace, every project in `AgenticWorkflow.slnx`) |

### The UI package (spec §4a "UI")

Sindri's UI is an [Avalonia UI](https://avaloniaui.net/) app, its own package `SindriUi` (`src/Sindri/Aw.Sindri.Ui*`), not a layer of `Sindri`:

- `Aw.Sindri.Ui`: views, view models, the typed client of Sindri's HTTP API, and ports for platform services (notifications, tray, opening apps, passkeys). `Aw.Sindri.Ui.Desktop` and `Aw.Sindri.Ui.iOS.Host`: each a thin head with the `Main`, composition and one adapter per port. A head holds no views or view models.
- Of Sindri it references only the wire contract, `Aw.Sindri.Contracts` ("The wire contract" below). It reaches Sindri only through the HTTP contract and two files under `AW_SINDRI_HOME`: the endpoint record it finds the API by (`control.json`) and the per-start human token it sends (`auth/human.token`) (declared `http` and `file` edges; check: `node scripts/check-deps.mjs` for the edges, `ARCH-UI-001` for Sindri types), and holds no logic of its own (factory addendum §17.27.1): every check and state change happens in Sindri's handlers.
- Compiled bindings only: `AvaloniaUseCompiledBindingsByDefault=true`, `x:DataType` on every view and template, no `ReflectionBinding`. View models carry no Avalonia types, so they test in the `unit` lane; views run headless (`Avalonia.Headless`) in the `integration` lane. Check: ArchUnitNET `ARCH-UI-001` (no UI type uses a Sindri type outside `Aw.Sindri.Contracts`; a view model, which lives under `Aw.Sindri.Ui.ViewModels`, uses no `Avalonia.*` type; a head has no view or view model); compiled bindings: the build default, the NativeAOT publish (`src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh`) and review. The UI projects are declared unshaped in `tests/Aw.Architecture.Tests/Packages.cs`, so the layer rules skip them and only the global ones apply.
- MIT-licensed Avalonia packages only; no Avalonia XPF or paid add-ons.

### The wire contract

`Aw.Sindri.Contracts` holds what goes over Sindri's wire: records, route and error-code constants and their JSON contexts. The Host and Sindri's clients reference it (`docs/csharp/sindri-contracts.md`). It uses the BCL, `Aw.Kernel` and Vogen only, does no I/O, hides secret properties in `ToString()` and reads JSON with fields it doesn't know. No project compiles the source of another `src/` project with `<Compile Include>`: move the type to a package that both may reference. Check: ArchUnitNET `ARCH-CONTRACT-001`.

## Dependency graph (§4b.1a, §4e)

- Tiers (`deps.yaml` is the tier table of record): 0 `Aw.Kernel` (+ `Data`, `Telemetry`, `Testing`), `Redaction`, `Embeddings` and `Analyzers` · 1 `Judge`, `Packets`, `Readiness`, `Context`, `SindriContracts`, `CodeIndex`, `Connectors`, `Forge`, `Launcher`, `RemoteLink`, `SandboxTools`, `Toolkit`, `Transcripts`, `UiDriver` · 2 `Evidence`, `BugFix`, `Executor`, `Meta` · 3 `Sindri` · 4 `SindriUi` (the Avalonia app; no project edge to Sindri itself: besides tier 0 it references `SindriContracts`, `RemoteLink` and `UiDriver`; Sindri's HTTP API, its endpoint record `control.json` and its human token `auth/human.token`). **Project** edges point strictly down the tiers. Read-only **`db`** and **`file`** edges may point down or across, never up. **`cli`** and **`http`** edges may point anywhere (a CLI or an HTTP API is a contract). Every edge is declared in `deps.yaml`. Tier 0 is the only tier with project references inside it, ordered by sublevel (0: `Aw.Kernel`, `Redaction`; 1: `Data`, `Telemetry`; 2: `Testing`); a tier-0 project references only a lower sublevel.
- Every edge is declared in `deps.yaml` (schema `schemas/deps.schema.json`) with its kind (`project`, `compose`, `cli`, `db`, `file`, `http`). An `http` edge calls another package's HTTP API, which that package declares as `routes` (route prefixes such as `/sindri/`); like `cli` it may point anywhere. Adding an edge is a reviewed change to `deps.yaml`. Check: `node scripts/check-deps.mjs`, which compares the declared edges with the project references, with the cli, db and file edges it scans in the TypeScript and shell source, and with the http, file and db edges it scans in the C# projects (a string literal starting with another package's route prefix, or every segment of another package's state path as literals in one file; `DEPS-KIND-004` for an http edge to a package with no routes).
- **Compose** (context spec §4): a `compose` edge lets a package's `Host` reference a lower-tier package's `Features` and `Infrastructure` projects to call their public static `Add…()` registration methods, and nothing else from them; everything else goes through the target's Core (Sindri composes `Context` this way, using the `IContextEngine` facade in `Aw.Context.Core`). It points down the tiers like a project edge and sits beside a project edge to the same package, through which the Host and Features reach the target's Core. Checks: `node scripts/check-deps.mjs` (`DEPS-COMPOSE-001`: a compose edge without its project edge or into a tier-0 package, or a Host reference into another package's Features or Infrastructure without a compose edge; any other project doing that is still `DEPS-PROJ-007`. The Host's compose references make the compose edge current; the project edge is current only through a Core reference) and `ARCH-COMPOSE-001` over the compiled Host.
- Fan-out: ≤ 4 non-tier-0 (domain) in-repo project references (`limits.projectFanOut`), ≤ 6 tier-0 building-block project references (`limits.tier0FanOut`), and ≤ 6 third-party packages (`limits.thirdPartyFanOut`) per project. `*.Host`, `*.Tests` and `*.Testing` projects are exempt; analyzers are excluded (packages with `PrivateAssets=all`, and project references with `OutputItemType=Analyzer`). Over any limit needs a recorded dated exception with a reason in `deps.yaml`. Check: `node scripts/check-deps.mjs` (`DEPS-FANOUT-002`, `DEPS-FANOUT-003`, `DEPS-FANOUT-004`). There is no cap on how many packages one package declares project edges to: the owner removed the per-package limit on 2026-10-12.
- **Test support:** `*.Testing` projects are test-support, like packages marked `test: true` in `deps.yaml` (e.g. `KernelTesting`). They may reference test-support packages without a declared edge, and only `*.Tests` and `*.Testing` projects may reference them. Production code never references test support. Check: `node scripts/check-deps.mjs`.
- **Analyzers:** `Aw.Analyzers` is declared as the `Analyzers` node in `deps.yaml`. It's referenced only with `OutputItemType="Analyzer"` (and `ReferenceOutputAssembly=false`), in a `.csproj` or a `Directory.Build` file, normally `Directory.Build.targets`. Such analyzer references are excluded from fan-out and from `DEPS-PROJ-001`; a runtime reference in a `Directory.Build` file fails `DEPS-PROJ-005`, and an analyzer reference without `OutputItemType="Analyzer"` fails `DEPS-PROJ-006`. Check: `node scripts/check-deps.mjs`. `Directory.Build.targets` wires `Aw.Analyzers` this way into every production project (not test code under `tests/`, not the analyzer itself); its rules are `AW1001`–`AW1009` and `AW1011`, severities in the root `.editorconfig`, each message naming the measured value, the limit and the fix.

## Adding code

- **New package:** `/new-package` (generator `scripts/scaffold/new-package.mjs`; contract `docs/csharp/scaffolds/new-package.md`).
- **New toolkit:** `/new-toolkit` (generator `scripts/scaffold/new-toolkit.mjs`; contract `docs/csharp/scaffolds/new-toolkit.md`). A toolkit is not a repo package: it lives outside the repo (default `$AW_SINDRI_HOME/toolkits/<name>/`), is not in `deps.yaml` or `AgenticWorkflow.slnx`, carries its own build rails, and gets the SDK (`src/Toolkit`, package `Aw.Sindri.Toolkit`) from the local folder feed `scripts/install-cs.sh` fills.
- **New use case:** `/new-slice` (generator `scripts/scaffold/new-slice.mjs`; contract `docs/csharp/scaffolds/new-slice.md`).
- **By hand**, the slice recipe is: (1) the failing test plus request and response records and a parameterless service stub whose `Handle` throws `NotSupportedException`, committed red but compiling; (2) the real assertion and the ports the service needs; (3) the service, with pure decisions on the domain type in `Core`; (4) the endpoint or CLI command in `Host`; (5) the explicit registration and the JSON context entries.
- Test rules: `.agents/rules/csharp-testing.md`.
- Rule records: every rule in spec §4b, and the rules the `csharp*.md` files add under its headings (listed in `docs/csharp/rule-records.md`), has a record in `rules/engineering/csharp/` naming its check and gap. A PR that adds a check id to a `csharp*.md` file adds it to the rule's record; `node scripts/check-rules.mjs` fails otherwise (`RULE-COVER-002`).

## Temporary code (§4b.6)

Mark a compatibility shim with `// @removeAfter YYYY-MM-DD: reason`. Give a real date and explain what must happen before removal.
`AW1010` checks ordinary C# comments and rejects undated “remove after” notes marked TODO, FIXME, HACK or TEMP. It skips XML docs.
Run `bash scripts/find-expired-remove-after.sh --expired --json` to list tracked C# and shell comments due today (UTC) or earlier.
Use `--as-of YYYY-MM-DD` to replay a scan and `--fail-on-expired` to exit 1 when any are due. The build never checks the clock.

## Porting old TypeScript behavior

The ports are done and nothing is ported now. When old TypeScript code is your reference for what a feature does, design the C# as if it were new: typed records through `AwJson`, one clear error for a bad document, a documented output and exit-code scheme, fresh schemas. Don't copy its quirks, file layout, state formats or byte-exact output. Only the hook contract above has to match.
