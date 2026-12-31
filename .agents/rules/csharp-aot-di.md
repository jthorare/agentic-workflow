---
description: C# composition and build — DI, ports, logging, analyzers, packages, AOT
globs:
  - "**/*.cs"
  - "**/*.csproj"
  - "global.json"
  - "Directory.*"
  - "nuget.config"
  - "BannedSymbols*.txt"
  - "**/.editorconfig"
  - "CodeMetricsConfig.txt"
  - "**/packages.lock.json"
paths:
  - "**/*.cs"
  - "**/*.csproj"
  - "global.json"
  - "Directory.*"
  - "nuget.config"
  - "BannedSymbols*.txt"
  - "**/.editorconfig"
  - "CodeMetricsConfig.txt"
  - "**/packages.lock.json"
alwaysApply: false
---

# C# Composition and Build Rules

Each rule names the check that enforces it. "Gap — R1b" means the check doesn't exist yet: follow the rule by hand and don't add new violations.

## Dependency injection (§4b.4)

- `Microsoft.Extensions.DependencyInjection`. **Each project owns one explicit, public extension method** that registers its own types (`services.AddSindriCore()`, `AddSindriFeatures()`, `AddSindriInfrastructure(environment)`); **only `Host` calls them and builds the container.** No assembly scanning (reflection, not AOT-safe).
- Projects that reference `Aw.Generators` as an analyzer call their internal generated registration method once from the public extension. Mark concrete types with `[AwService(AwServiceLifetime.Scoped)]`. To share a scoped or singleton implementation, repeat the attribute with each interface as the second argument. Keep factories and order-sensitive sets explicit. In `Aw.Sindri.Features`, use `[AwCommand]`, `[AwUngatedCommand]` or `[AwQuery]` on the handler, with `typeof(MyValidator)` for custom validation. These invoke the existing command and query methods.
- So `Core`, `Features` and `Infrastructure` may reference `Microsoft.Extensions.DependencyInjection.Abstractions` (for `Core`, alongside Vogen for its typed ids, its only packages besides `Aw.Kernel`). `Aw.Kernel` stays BCL-only: no `IConfiguration` in Kernel signatures. `Host` never builds an `Infrastructure` settings type: `Composition` passes the environment (a `Func<string, string?>`, `Environment.GetEnvironmentVariable` in `Program.cs`, a lambda in tests; never `IConfiguration`: `Aw.Kernel.Telemetry`'s OpenTelemetry closure brings `Microsoft.Extensions.Configuration` into every host, and nothing may use it) to `Add<Name>Infrastructure(environment)`, and `Infrastructure` reads its own settings (an `internal` `<Name>Settings` record: the state directory, a connection string). A technology swap changes `Infrastructure` and the one `Add…()` call in `Composition`, never the rest of `Host`.
- Decorators are registered in the **owning project's `Add…()` method** (outermost first), never in `Host`: `Compose` only calls the projects' `Add…()` methods (choosing one where `Infrastructure` offers several, Seams below), registers the clock, and passes the environment to the `Infrastructure` `Add…()` it picks. It may also register the package's AwJson options (`AwJson.CreateOptions(<Name>JsonContext.Default)`) as a singleton, for an `Infrastructure` adapter that persists JSON: the adapter takes `JsonSerializerOptions` and never references the host's context (which `ARCH-DIR-003` refuses).
- Each `Host` exposes one `internal static IServiceCollection Compose(IServiceCollection, Func<string, string?> environment, TimeProvider)` that `Program.cs` and the DI validation test both call, so the test covers the real composition. The one exception is the Sindri Host's `ComposeClient` (#3727): CLI verbs that only call the running control plane build this smaller container, so startup skips the ledger, skills and Temporal registrations. It has its own DI validation test, plus a test that each of its registrations exists in `Compose` with the same lifetime. Add a second composition only for verbs that need no store, never to hide a dependency, and only with the same pair of tests.
- Constructor injection only; no service locator; no `IServiceProvider` outside `Host`, with **one exception**: the `IServiceProvider` parameter of a registration factory lambda inside a project's own `Add…()` method. M.E.DI has no decorator support, so that's how a decorator wraps its service:

  ```csharp
  services.AddScoped<StartItemService>();
  services.AddScoped<IValidator<StartItemRequest>, StartItemValidator>();
  services.AddScoped<IService<StartItemRequest, StartItemResponse>>(static sp =>
      new ValidatingService<StartItemRequest, StartItemResponse>(
          sp.GetRequiredService<StartItemService>(),
          sp.GetRequiredService<IValidator<StartItemRequest>>()));
  ```

  The lambda only resolves and constructs; it holds no logic. Check: ArchUnitNET `ARCH-DI-001`. It flags the locator types (`IServiceProvider`, `IKeyedServiceProvider`, `IServiceScopeFactory`, `IServiceScope`, `AsyncServiceScope`, `ActivatorUtilities`, `IServiceProviderIsService`, and the extension classes behind `GetService<T>`/`GetRequiredService<T>`) anywhere except `Host` (with `Program`; in the small shape the `App` root namespace and `App.Commands`) and `*ServiceCollectionExtensions` classes. It can't tell the factory lambda from another member of that class, so keep those classes to registrations. Avalonia's XAML compiler passes a markup `IServiceProvider` through code it generates (the `CompiledAvaloniaXaml` namespace, nested `XamlClosure_N` types, `!XamlIl…` members); that code is exempt, hand-written code in the same class is not.
- Lifetimes: services and repositories scoped per request/command; pure domain services singletons; `TimeProvider` singleton (`FakeTimeProvider` in tests).
- Every host has a DI validation test over `Compose`: it builds with `ValidateOnBuild` + `ValidateScopes`, then **resolves every registered `IService<,>` inside a scope**, because `ValidateOnBuild` can't see what a factory lambda resolves (a missing validator would otherwise fail only at run time). Production `Program.cs` skips the validation flags (CLI startup time); the test carries them. Check: that test (per host).

## Seams (§4b.6, factory addendum §17.20–17.21)

The C# schemas carry the distribution and multiplayer seams from their first commit: idempotent events, the event envelope (`actor`, `tenant`, `ring`, `causation`, `correlation`, `trace`) and a transactional outbox (`outbox_commands`, `IOutbox` in `Aw.Kernel`). The other seams are **planned, not in `Aw.Kernel` yet**: `ILedgerStore` (with a shared contract suite), `IBus`, `ISecrets`, `ILease`, `ILauncher` and `IScheduler`, in `Aw.Kernel`/`Aw.Kernel.Telemetry` (`Aw.Kernel.Telemetry` exists: its own port is `ILogSink`, with `LogSinkContract` in `tests/Aw.Kernel.Telemetry.Testing`). Until a planned port lands, a package that needs it declares it in its own `Core`; it moves to Kernel when a second package needs it. `actor` is set by the host process, never by the caller.

**Every external technology sits behind a port, so it can be swapped.** Database, cache, queue or bus, file system,
processes, HTTP clients, git, containers, model CLIs, secrets, clock and ids: `Core` declares the port as an interface,
or uses a Kernel one that exists today (`IReadRepository`, `IUnitOfWork`/`IUnitOfWorkFactory`, `IOutbox`,
`IIdGenerator`, and the BCL's `TimeProvider`); a planned one (above) is declared in the package's `Core` until it lands.
`Core` and `Features` never reference a technology package or its types (`Microsoft.Data.*`, `Npgsql`, a Redis or
queue client, `System.Net.Http`, `System.IO` file access, `System.Diagnostics.Process`); they see only the port.
In the small shape this holds by namespace: `Aw.<Pkg>.App.Features.*` and `Commands` use no technology type, and only
`Composition` uses `Aw.<Pkg>.App.Infrastructure.*`. Check: `ARCH-PORT-001` and `ARCH-PORT-002` (`tests/Aw.Architecture.Tests`).

**Picking an adapter.** Each real implementation of a port is an `Infrastructure` adapter. A second technology for the
same port lives in the same `Infrastructure` project behind its own registration method, `Add<Name><Tech>Infrastructure()`
(e.g. `AddItemsSqliteInfrastructure(environment)` and `AddItemsPostgresInfrastructure(environment)`); its package comes in through a
`Directory.Packages.props` review. `Composition` in the `Host` picks the adapter by which `Add…()` it calls, and
`Infrastructure` reads that adapter's own settings from the environment `Composition` passes (DI above). `Aw.Kernel.Data`
is SQLite-specific today; a second engine needs its own data package, `Aw.Kernel.Data.<Engine>`, added when needed.

**Contracts.** Every port has a contract test suite that the in-memory fake and every real adapter pass, so a new
adapter (PostgreSQL instead of SQLite, a remote queue instead of the outbox table) is proven by the same tests. A Kernel
port's suite is an `Aw.Kernel.Testing` base: `ReadRepositoryContract`, `UnitOfWorkContract` and `OutboxContract`, which the
in-memory fakes (`InMemoryUnitOfWorkFactory`, `InMemoryOutbox`) and the `Aw.Kernel.Data` adapters (`SqliteReadRepository`,
`SqliteUnitOfWorkFactory`, `SqliteOutbox`) pass, and `IdGeneratorContract`, which the fake `SequentialIdGenerator` and the
judge's `RandomIdGenerator` pass (the fake is deterministic by design, so its binding sets `Deterministic`: two fresh
fakes repeat one sequence, where two fresh real generators share no id). A package's own port's suite lives in `Aw.<Pkg>.Testing` (spec §4b.5) and derives from a Kernel base
where one fits. BCL ports (`TimeProvider`, faked by `FakeTimeProvider`) are exempt.

Name ports for what the code needs (`IItemStore`, `IJobQueue`), not for the technology (`ISqliteItems`,
`IRedisCache`). Don't add a port for something with one obvious BCL implementation and no I/O (collections,
`JsonSerializer` through AwJson, `CancellationToken`).

## Logging and telemetry (§4b.1, §4d)

- Hosts start `Aw.Kernel.Telemetry` once per process, in `Compose`: `services.AddKernelTelemetry(TelemetryOptions.FromEnvironment("<service>", environment, clock))` (level `AW_LOG_LEVEL`; an unknown level logs one `AW-TELEMETRY-001` warning and stays at information). `Program.cs` resolves `TelemetryRuntime` right after building the container, so the container owns it and flushes it on exit (an http host does it in `LoopbackBinding.Build`, which `Program.cs` and its tests share). Log lines are JSON (one object per line) on standard error by default; **exporting is off by default**, and an exporter is an adapter the host opts into. Recipe: `docs/csharp/telemetry.md`.
- Log through `[LoggerMessage]` source-generated methods (`CA1848`). Put structured values in fields, never secrets: `Aw.Redaction` scrubs every log line, span and metric before it leaves the process, withholds secret-named fields and tags whole, and drops what it can't rewrite (span events and links, metric tags). Check: the scrubbing tests in `tests/Aw.Kernel.Telemetry.Tests`.
- Use `ActivitySource`/`Meter` names under `Aw.` (the default listen pattern `Aw.*`). Metric tags are small fixed sets.

## Build settings and analyzers (§4b.6)

- `global.json` pins the SDK. `Directory.Build.props` sets `Nullable`, `LangVersion=latest`, `ImplicitUsings`, `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `EnableNETAnalyzers=false` (the pinned NetAnalyzers package owns the CA rules), `GenerateDocumentationFile`, NuGet audit (high and critical advisories, `NU1903`/`NU1904`, fail the build), and `RestorePackagesWithLockFile` (locked mode in CI). Severity lives in `.editorconfig` (the bulk `error` baseline plus explicit lines); **never add `AnalysisLevel`**: with the SDK analyzers off it is silently ignored. Don't override these per project, except through the two role switches below.
- **Project roles** (from the name, in `Directory.Build.props`): `*.Tests` and `*.Testing` are test projects, `*.Host` hosts, `*.Analyzers` and `*.Generators` build-time Roslyn components; **every other project is a library** (`Core`, `Features`, `Infrastructure`, a small package's `App`, Kernel, `Redaction`) and gets `IsAotCompatible=true`. A library opts out only with `AwAotCompatible=false` and a comment saying why (e.g. `Evidence`: Playwright for .NET has no NativeAOT). A non-`Core` project opts into the Core banned-symbol list with `AwBannedSymbols=true` (every production project already gets `BannedSymbols.All.txt`).
- **Lock files:** CI fails on a missing `packages.lock.json` (`AW0001`, `Directory.Build.targets`) and on a lock file restore changed or a package that isn't signed (`scripts/dotnet-verify-packages.sh`: lock files present and unchanged, signature-verified locked restore, `dotnet nuget verify --all`).
- `Directory.Packages.props`: Central Package Management with versions pinned as **`[x.y.z]`** (a bare `x.y.z` is only a minimum). **New packages are at least 14 days old** on nuget.org. Analyzers come in as `GlobalPackageReference` and get the same review as runtime dependencies (they run code in every build).
- `nuget.config` maps every package to nuget.org only. Don't add sources.
- **One owner per rule:** where analyzer packs overlap (for example `CA2007` vs `MA0004`), `.editorconfig` names the owner and disables the other. Every rule agents must obey has an explicit severity — never `suggestion`.
- **Ratchet:** existing violations live in the `#### Ratchet baseline (spec §4b.6) ####` block at the end of the root `.editorconfig`, below the sentinel line `# ---- ratchet-baseline: generated entries only below this line ----` (one section per file, lowering only the named rule); that part may only shrink. Not a `baseline.globalconfig`: a global config can't lower a rule that `.editorconfig` sets (editorconfig wins), and global-config sections need absolute paths. Check: `node scripts/ci/check-editorconfig-ratchet.mjs` (runs in CI; blocks baseline growth, `AW1011` rows, and unauthorized suppressions).
- **Size limits:** file ≤ 300 lines (`AW1005`, `wc -l`; generated files and audited declarative registries — `*JsonContext*.cs`, `*ServiceCollectionExtensions*.cs`, `*Errors.cs`, `*Labels.cs`, `*Catalog.cs`, `*CommandTable.cs`, `Usage.cs`, `SandboxCopy.cs`, `RecordSql.cs` — exempt); line ≤ 160 chars (`AW1011` on registries plus `scripts/ci/check-line-length-diff.mjs` on PR diffs; comments, raw strings, single-token URLs exempt); method ≤ 40 lines (`MA0051`; `*ServiceCollectionExtensions*.cs` exempt); cyclomatic complexity ≤ 10 (`CA1502`, `CodeMetricsConfig.txt`); parameters ≤ 5 (`AW1006`; overrides/implementations at base, class ctors by `AW1007`/`AW1008`, record ctors and lambdas exempt).
- **Test projects:** The test policy applies **by location**: every `*.Tests` and `*.Testing` project lives under `tests/` (including `tests/Aw.Kernel.Testing/`), and #89's `tests/.editorconfig` (`root = false`) covers everything there; outside `tests/` it doesn't apply. It sets: `CA1707` (underscore test names), `CA2007` and `CA1515` (xUnit needs public test classes; xUnit1030 forbids `ConfigureAwait(false)` in tests) are off; `GenerateDocumentationFile` stays `true` (IDE0005 needs it) with `CS1591` off.
- **`ConfigureAwait`:** `CA2007` owns it (`MA0004` is off) and, per #89, applies to libraries (`dotnet_code_quality.CA2007.output_kind = DynamicallyLinkedLibrary`). Library code writes `.ConfigureAwait(false)` on every `await`, every `await using` (`await using (x.ConfigureAwait(false)) { … }`, including `CreateAsyncScope()`) and every `await foreach`. Host templates use the same forms so code moved into a library stays compliant.
- **No TODO comments** (`MA0026`): finish the work or open a work item.
- **File name matches the type** (`MA0048`): one top-level type per file. Slice `*Contracts.cs` under `Features` (`**/Features/**/*Contracts.cs`, `**/*.Features/**/*Contracts.cs`) are exempt; `ARCH-CONTRACTS-001` enforces record/record-struct/enum DTOs only.
- Fix a warning; don't suppress it. A `#pragma warning disable` or `[SuppressMessage]` needs a `Justification` and is reviewed like an override.

## AOT scope (§4b.6)

| Entry point | Build |
|---|---|
| Hook binaries; `judge`, `bugfix-state` CLIs | NativeAOT |
| The Sindri host (`sindri serve`, the CLI and the Temporal worker in it) | Framework-dependent (owner, 2026-10-11, README X54): the Temporal .NET SDK has no trimming support (temporalio/sdk-dotnet#286). The adapter `Aw.Sindri.Workflows` sets `AwAotCompatible=false` with that reason; every other Sindri library keeps `IsAotCompatible=true` |
| `aw-readiness`, `aw-packets`, `aw-meta` (standalone CLIs before the switch, §4c) | NativeAOT |
| `Evidence` (ui-evidence) | Framework-dependent (Playwright for .NET has no NativeAOT) |
| `Aw.Sindri.Ui.Desktop` (the Avalonia app) | NativeAOT; compiled bindings only (`AvaloniaUseCompiledBindingsByDefault`, `x:DataType` on every view, no `ReflectionBinding`) |

Every library project (see Project roles below: everything except `*.Tests`, `*.Testing`, `*.Host`, `*.Analyzers`, `*.Generators`) gets `IsAotCompatible=true` from the root build files; `Evidence`'s libraries opt out with `AwAotCompatible=false` and the reason. `PublishAot=true` only on the entry points above (a Host, or a small package's `App`), in their own project files, and only under a runtime identifier: `<AwAotEntryPoint>true</AwAotEntryPoint>` plus `<PublishAot Condition="'$(RuntimeIdentifier)' != ''">true</PublishAot>` (what `/new-package` generates). An unconditional `PublishAot` makes a plain restore put the host's ILCompiler pack under a host-RID section of `packages.lock.json`, so the committed lock file would differ between macOS and Linux and CI's locked restore would refuse it; `AwAotEntryPoint` keeps `InvariantGlobalization` and the trim, AOT and single-file analyzers on in every build, JIT included (`Directory.Build.targets`; a Host isn't a library, so `IsAotCompatible` doesn't cover it). AOT publishing (`dotnet publish -r <rid>`, with the committed lock files set aside; e.g. `src/Readiness/aot-smoke/run.sh`) runs in its own CI job and in releases; local builds and tests are JIT.
