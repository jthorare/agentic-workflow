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

    private const string Use = "export const run = Effect.gen(function* () {\n  const sql = yield* ";

    /// <summary>The repo's files.</summary>
    public static IReadOnlyList<RepoFile> Files { get; } =
    [
        new("packages/effect/package.json", "{ \"name\": \"effect\", \"exports\": { \".\": \"./src/index.ts\", \"./sql\": \"./src/sql/index.ts\" } }"),
        new(RootBarrel, "export * from \"./sql/index.ts\";\nexport * as Clock from \"./Clock.ts\";\n"),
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
        new(SideEffectConsumer, "import \"effect/sql\";\n"),
    ];
}
