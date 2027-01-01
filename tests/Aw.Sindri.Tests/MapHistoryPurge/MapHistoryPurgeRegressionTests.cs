using Aw.Context.Core.Concepts;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Map;
using Aw.Context.Testing.Map;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.MapHistoryPurge;

/// <summary>End-to-end regression test for GitHub issue #7277: <see cref="IContextMap.PurgeExpired"/> deletes each excess map version in its own SQLite transaction.</summary>
public sealed class MapHistoryPurgeRegressionTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Purge_deletes_each_excess_version_in_its_own_sqlite_transaction()
    {
        var ct = TestContext.Current.CancellationToken;
        var yaml = $"schemaVersion: 1\nuser: golden\nrepos:\n  - {{ name: {FixtureMap.Repo}, path: /work/{FixtureMap.Repo} }}\n";
        await using var host = await GoldenHost.Start(
            temporary: true,
            ct,
            yaml,
            extra: static services => _ = services.Replace(ServiceDescriptor.Singleton<IConceptAnswerFills>(new NoConceptAnswerFills())));

        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        await using var diScope = host.App.Services.CreateAsyncScope();
        var engine = diScope.ServiceProvider.GetRequiredService<IContextEngine>();

        await ImportVersions(engine, FixtureMap.WriteTo(host.Home), MapRetention.RetainedVersions + 3, ct);
        clock.Advance(TimeSpan.FromDays(91));

        var dbPath = Path.Combine(host.Home, "context", "context.db");
        InstallRefuseSecondDeleteTrigger(dbPath);

        var purged = await engine.PurgeExpired(ct);

        Assert.True(purged.IsError);
        Assert.Equal("SND-CONTEXT-004", purged.Error.Code);

        var remainingIds = ReadMapVersionIds(dbPath);
        Assert.DoesNotContain(1, remainingIds);
        Assert.Contains(2, remainingIds);
    }

    private static async Task ImportVersions(IContextEngine engine, string file, int count, CancellationToken ct)
    {
        var scope = new ContextScope(
            Settings: null,
            [new ContextRepo(ContextRepoName.From(FixtureMap.Repo), $"/work/{FixtureMap.Repo}")],
            new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));
        var preview = await engine.PreviewMap(file, scope, ct);
        Assert.True(preview.IsSuccess, preview.IsError ? preview.Error.Message : string.Empty);

        for (var i = 0; i < count; i++)
        {
            var imported = await engine.ImportMap(file, preview.Value.Hash, scope, ct);
            Assert.True(imported.IsSuccess, imported.IsError ? imported.Error.Message : string.Empty);
        }
    }

    private static void InstallRefuseSecondDeleteTrigger(string dbPath)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
        connection.Open();
        using var createTrigger = connection.CreateCommand();
        createTrigger.CommandText =
            "CREATE TRIGGER refuse_second_delete BEFORE DELETE ON map_version WHEN OLD.id = 2 " +
            "BEGIN SELECT RAISE(ABORT, 'stop on second version'); END";
        _ = createTrigger.ExecuteNonQuery();
    }

    private static List<int> ReadMapVersionIds(string dbPath)
    {
        var ids = new List<int>();
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT id FROM map_version ORDER BY id";
        using var reader = query.ExecuteReader();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        return ids;
    }

    private sealed class NoConceptAnswerFills : IConceptAnswerFills
    {
        public void Start(ContextScope scope)
        {
        }
    }
}
