using Aw.Context.Core.Extract;

namespace Aw.Context.Testing.Fixtures;

/// <summary>
/// A synthetic repo shaped like Effect (issue 2983): one package whose root and 'sql' subpath are barrels ('export * as SqlClient from', 'export *'), a service
/// defined in a file under them, and consumers in another package that import it by subpath, by the package root, by a relative path to the barrel, renamed,
/// as a namespace of the barrel and as a namespace of the service file. Each consumer does 'yield* SqlClient.SqlClient'. The answer key
/// tests/fixtures/code-index/effect/barrels.expected.json names the file each consumer's name is declared in.
/// </summary>
public static class EffectBarrelRepo
{
    /// <summary>The file that declares the service.</summary>
    public const string Service = "packages/effect/src/sql/SqlClient.ts";

    /// <summary>The 'sql' subpath barrel: it re-exports the service file as a namespace.</summary>
    public const string SqlBarrel = "packages/effect/src/sql/index.ts";

    /// <summary>The package root barrel: it re-exports the 'sql' barrel with a star.</summary>
    public const string RootBarrel = "packages/effect/src/index.ts";

    /// <summary>A consumer that imports the barrel for its effects only, with no named binding.</summary>
    public const string SideEffectConsumer = "packages/app/src/sideEffect.ts";

    /// <summary>The file that declares the Logger tag (a Context.Tag class), the Metrics tag (a GenericTag) and the Cache service (an Effect.Service class).</summary>
    public const string Services = "packages/effect/src/services.ts";

    /// <summary>A consumer that yields Logger, imported from the package root.</summary>
    public const string YieldsLogger = "packages/app/src/uses/yieldsLogger.ts";

    /// <summary>A consumer that reaches Metrics and Cache through Effect.flatMap, pipe and .pipe.</summary>
    public const string PipesTags = "packages/app/src/uses/pipesTags.ts";

    /// <summary>A consumer that yields names that are not tags.</summary>
    public const string NotTags = "packages/app/src/uses/notTags.ts";

    /// <summary>A consumer that names tags only in comments and strings.</summary>
    public const string OnlyText = "packages/app/src/uses/onlyText.ts";

    /// <summary>The file that builds the Logger and Metrics layers (Layer.succeed, Layer.effect) and a Context.make of Logger.</summary>
    public const string Layers = "packages/effect/src/layers.ts";

    /// <summary>The file that wires layers: Layer.mergeAll of two layers and Layer.provide of a third.</summary>
    public const string Wiring = "packages/app/src/live.ts";

    /// <summary>The first driver file; its 'layer' is wired in <see cref="Wiring"/>.</summary>
    public const string PgDriver = "packages/drivers/src/pg.ts";

    /// <summary>A file that passes names that are no layers to Layer.provide.</summary>
    public const string NotLayers = "packages/app/src/notLayers.ts";

    private const string Use = "export const run = Effect.gen(function* () {\n  const sql = yield* ";

    private static readonly string[] _driverNames = ["pg", "mysql", "sqlite", "mssql", "libsql", "d1", "clickhouse", "bun", "node", "wasm"];

    /// <summary>The ten driver files; each builds a layer of the SqlClient service.</summary>
    public static IReadOnlyList<string> DriverFiles { get; } = [.. _driverNames.Select(static n => $"packages/drivers/src/{n}.ts")];

    /// <summary>The repo's files.</summary>
    public static IReadOnlyList<RepoFile> Files { get; } =
    [
        new("packages/effect/package.json", "{ \"name\": \"effect\", \"exports\": { \".\": \"./src/index.ts\", \"./sql\": \"./src/sql/index.ts\" } }"),
        new(RootBarrel, "export * from \"./sql/index.ts\";\nexport * from \"./services.ts\";\nexport * as Clock from \"./Clock.ts\";\n"),
        new(SqlBarrel, "export * as SqlClient from \"./SqlClient.ts\";\n"),
        new(Service, "export const SqlClient = Context.Service<SqlClient>(\"effect/sql/SqlClient\");\nexport const make = () => 1;\n"),
        new("packages/effect/src/Clock.ts", "export const now = () => 0;\n"),
        new("packages/app/package.json", "{ \"name\": \"app\" }"),
        new("packages/app/src/bySubpath.ts", "import { SqlClient } from \"effect/sql\";\n" + Use + "SqlClient.SqlClient;\n});\n"),
        new("packages/app/src/byRoot.ts", "import { SqlClient } from \"effect\";\n" + Use + "SqlClient.SqlClient;\n});\n"),
        new("packages/app/src/byRelativeBarrel.ts", "import { SqlClient } from \"../../effect/src/sql/index.ts\";\n" + Use + "SqlClient.SqlClient;\n});\n"),
        new("packages/app/src/byRename.ts", "import { SqlClient as Db } from \"effect/sql\";\n" + Use + "Db.SqlClient;\n});\n"),
        new("packages/app/src/byNamespaceOfBarrel.ts", "import * as Sql from \"effect/sql\";\n" + Use + "Sql.SqlClient.SqlClient;\n});\n"),
        new("packages/app/src/byNamespaceOfFile.ts", "import * as SqlClient from \"effect/sql/SqlClient\";\n" + Use + "SqlClient.SqlClient;\n});\n"),
        new(Services, "export class Logger extends Context.Tag(\"effect/Logger\")<Logger, { readonly log: (m: string) => Effect.Effect<void> }>() {}\n"
            + "export const Metrics = Context.GenericTag<MetricsApi>(\"effect/Metrics\");\n"
            + "export class Cache extends Effect.Service<Cache>()(\"effect/Cache\", { succeed: { get: () => 1 } }) {}\n"),
        new(YieldsLogger, "import { Logger } from \"effect\";\n" + Use + "Logger;\n});\n"),
        new(PipesTags, "import { Cache, Metrics } from \"effect\";\nexport const a = Effect.flatMap(Metrics, (m) => m.read);\nexport const b = pipe(Cache, Effect.map((c) => c.get()));\n"),
        new(NotTags, "import { Clock } from \"effect\";\n" + Use + "Clock.now;\n  const other = yield* Missing;\n});\n"),
        new(OnlyText, "import { Logger, Metrics } from \"effect\";\n// const l = yield* Logger;\n/* Effect.flatMap(Metrics, f) */\nexport const text = \"yield* Logger\";\n"),
        new(SideEffectConsumer, "import \"effect/sql\";\n"),
        new(Layers, "import { Logger, Metrics } from \"./services.ts\";\n"
            + "export const LoggerLive = Layer.succeed(Logger, { log: () => Effect.void });\n"
            + "export const MetricsLive = Layer.effect(Metrics, Effect.sync(() => ({ read: 1 })));\n"
            + "export const Defaults = Context.make(Logger, { log: () => Effect.void });\n"),
        new(Wiring, "import { LoggerLive, MetricsLive } from \"../../effect/src/layers.ts\";\nimport * as Pg from \"../../drivers/src/pg.ts\";\n"
            + "export const AppLive = Layer.mergeAll(MetricsLive, Pg.layer).pipe(Layer.provide(LoggerLive));\n"),
        new(NotLayers, "import { Clock } from \"effect\";\nexport const a = Layer.provide(Clock.now);\nexport const b = Layer.provide(Missing);\n"),
        .. DriverFiles.Select(static (path, i) => new RepoFile(path, i % 2 == 0
            ? "import * as SqlClient from \"effect/sql/SqlClient\";\nexport const layer = Layer.effect(SqlClient.SqlClient, Effect.sync(() => SqlClient.make()));\n"
            : "import { SqlClient } from \"effect/sql\";\nexport const layer = Layer.scoped(SqlClient.SqlClient, Effect.sync(() => SqlClient.make()));\n")),
    ];
}
