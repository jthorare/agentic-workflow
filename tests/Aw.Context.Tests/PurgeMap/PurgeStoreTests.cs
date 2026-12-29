using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Graph;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Map;
using Aw.Context.Tests.Map;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.PurgeMap;

/// <summary>What deleting versions does to the real store file (#7277): it stops between versions, keeps what a person decided and needs little room.</summary>
[Trait("Lane", "integration")]
public sealed class PurgeStoreTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly ContextStoreSettings _settings;
    private readonly ContextDatabase _database;

    public PurgeStoreTests()
    {
        _settings = SettingsFromEnvironment.Read(_home.Environment);
        _database = new ContextDatabase(_settings, new FakeTimeProvider());
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    private static CancellationToken None => TestContext.Current.CancellationToken;

    private SqliteGraphStore Store(TimeSpan pause) => new(_database, _settings) { DeletePause = pause, DeleteBatch = 8 };

    [Fact]
    public async Task A_stop_in_the_middle_leaves_every_listed_version_whole_and_the_next_run_goes_on()
    {
        var waiting = Store(TimeSpan.FromMinutes(5));   // it stops after the first batch of the first version
        var versions = await Save(waiting, count: 4, nodes: 20);
        var whole = Canonical.Of((await waiting.Read(versions[1], None)).Value);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(None);
        var delete = waiting.Delete(versions[..3], stop.Token).AsTask();
        while ((await waiting.Versions(None)).Value.Count == 4)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), None);
        }

        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => delete);

        Assert.Equal(versions[1..].Order(), (await waiting.Versions(None)).Value.Select(static v => v.Number).Order());
        Assert.Equal(whole, Canonical.Of((await waiting.Read(versions[1], None)).Value));
        Assert.NotEmpty((await waiting.Read(versions[0], None)).Value.Nodes);   // half gone, and in no list

        _ = await Save(waiting, count: 1, nodes: 20);   // a build sweeps crashed builds, not a deletion in progress
        Assert.NotEmpty((await waiting.Read(versions[0], None)).Value.Nodes);

        Assert.Equal(1, (await Store(TimeSpan.Zero).Delete([], None)).Value);
        Assert.Empty((await waiting.Read(versions[0], None)).Value.Nodes);
        Assert.Equal(0, Rows("SELECT count(*) FROM edge WHERE map_version NOT IN (SELECT id FROM map_version)"));
    }

    private long Rows(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _settings.DatabasePath, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // the tests' own constant statements
        command.CommandText = sql;
#pragma warning restore CA2100
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public async Task Deleting_versions_keeps_what_a_person_decided_and_the_current_version()
    {
        var store = Store(TimeSpan.Zero);
        var versions = await Save(store, count: 3, nodes: 20);
        var decided = (await store.Overrides(None)).Value;
        var current = Canonical.Of((await store.Read(versions[^1], None)).Value);

        var deleted = (await store.Delete(versions, None)).Value;

        Assert.Equal(2, deleted);   // the current one is refused even when named
        Assert.NotEmpty(decided);
        Assert.Equal(decided, (await store.Overrides(None)).Value);
        Assert.Equal(current, Canonical.Of((await store.Read(versions[^1], None)).Value));
    }

    // A reader that holds its snapshot keeps the log from being reused. The purge must not fill the disk then.
    [Fact]
    public async Task A_full_log_stops_the_deletion_and_a_later_run_finishes_it()
    {
        const long limit = 256 * 1024;
        var store = new SqliteGraphStore(_database, _settings) { DeletePause = TimeSpan.Zero, DeleteBatch = 100, DeleteLogLimit = limit };
        var versions = await Save(store, count: 6, nodes: 400);
        _ = Checkpoint();
        await using var reader = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _settings.DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await reader.OpenAsync(None);
        await using (var snapshot = reader.BeginTransaction(deferred: true))
        {
            await using var count = reader.CreateCommand();
            count.Transaction = snapshot;
            count.CommandText = "SELECT count(*) FROM map_version";
            _ = await count.ExecuteScalarAsync(None);

            var stopped = (await store.Delete(versions[..5], None)).Value;

            Assert.InRange(stopped, 0, 4);
            Assert.InRange(new FileInfo(_settings.DatabasePath + "-wal").Length, limit, 4 * limit);
        }

        _ = Checkpoint();
        var left = "SELECT count(*) FROM node WHERE map_version <> " + versions[^1].ToString(CultureInfo.InvariantCulture);
        for (var run = 0; run < 100 && Rows(left) > 0; run++)
        {
            _ = (await store.Delete(versions[..5], None)).Value;
        }

        Assert.Equal(0, Rows(left));   // and a version that was only half gone is finished too
        _ = Assert.Single((await store.Versions(None)).Value);
    }

    [Fact]
    public async Task The_file_stops_growing_because_freed_pages_are_used_again()
    {
        var store = new SqliteGraphStore(_database, _settings) { DeletePause = TimeSpan.Zero };
        var versions = await Save(store, count: 30, nodes: 400);
        var size = Checkpoint();

        _ = (await store.Delete(versions[..25], None)).Value;
        _ = await Save(store, count: 20, nodes: 400);

        Assert.InRange(Checkpoint(), 1, size + (size / 10));   // without a VACUUM
    }

    private long Checkpoint()
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _settings.DatabasePath, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
        _ = command.ExecuteNonQuery();
        return new FileInfo(_settings.DatabasePath).Length;
    }

    private static async Task<int[]> Save(SqliteGraphStore store, int count, int nodes)
    {
        var repo = ContextRepoName.From("aw-split-panes");
        var keys = Enumerable.Range(0, nodes).Select(static i => NodeKey.From(string.Create(CultureInfo.InvariantCulture, $"code:src/layout/Pane{i}.ts"))).ToArray();
        var saved = new int[count];
        for (var version = 0; version < count; version++)
        {
            var graph = new GraphSnapshot(
                [.. keys.Select(static k => new GraphNode(k, k.Value, Provenance.Deterministic))],
                [.. keys.Select((k, i) => new GraphEdge(k, keys[(i + 1) % keys.Length], EdgeType.PartOf, Provenance.Deterministic, 1.0, [new EvidenceRef(RecordKey.From("repo:aw-split-panes/" + k.Value))]))],
                [],
                []);
            var map = new MapImport(repo, "a41b07d", graph, [new MapOverride(OverrideAction.Reject, keys[0], "avery", SampleMap.At)]);
            saved[version] = (await store.SaveCurrent(map, SampleMap.At.AddMinutes(version), None)).Value.Number;
        }

        return saved;
    }
}
