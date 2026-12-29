using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Proposals;
using Aw.Context.Infrastructure.Graph;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Map;
using Aw.Kernel.Data;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Map;

/// <summary>What a failed, cancelled or crashed save leaves behind, and the upgrade of an S-1A store (integration, a temp home).</summary>
public sealed class GraphStoreFailureTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly ContextStoreSettings _settings;
    private readonly ContextDatabase _database;

    public GraphStoreFailureTests()
    {
        _settings = SettingsFromEnvironment.Read(_home.Environment);
        _database = new ContextDatabase(_settings, new FakeTimeProvider());
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task A_failed_save_leaves_no_version_and_the_current_one_stays_current()
    {
        var store = new SqliteGraphStore(_database, _settings);
        var first = (await store.SaveCurrent(SampleMap.Build(), SampleMap.At, Ct)).Value;
        var map = SampleMap.Build(" (2)");
        var broken = map with { Graph = map.Graph with { Edges = [.. map.Graph.Edges, map.Graph.Edges[0]] } };   // a duplicate edge: the UNIQUE index refuses it mid-write

        var saved = await store.SaveCurrent(broken, SampleMap.At, Ct);

        Assert.Equal("SND-CONTEXT-004", saved.Error.Code);
        Assert.Equal(first.Number, Assert.Single((await store.Versions(Ct)).Value).Number);
        Assert.Equal(1L, await Count("SELECT count(*) FROM map_version"));
        Assert.Equal(Canonical.Of(SampleMap.Build().Graph), Canonical.Of((await store.Read(first.Number, Ct)).Value));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_propose_whose_run_list_cant_be_saved_leaves_no_propose_rows()
    {
        var store = new SqliteGraphStore(_database, _settings);
        _ = await store.SaveCurrent(SampleMap.Build(), SampleMap.At, Ct);
        var rows = await Count("SELECT count(*) FROM map_override");
        await Execute("CREATE TRIGGER refuse_run BEFORE INSERT ON proposal_run BEGIN SELECT RAISE(ABORT, 'the run list is refused'); END");
        var proposal = new ScopeProposal("run-1", ContextRepoName.From("aw-split-panes"), [new ProposedSurface("Zoom", Key: null, NodeKind.Feature)]);
        var row = new MapOverride(OverrideAction.Propose, NodeKey.From("feature:zoom"), "service:engine", SampleMap.At, "Zoom", Proposal: new ProposalPayload("run-1", ContextRepoName.From("aw-split-panes"), NodeKind.Feature));

        var proposed = await store.Propose(proposal, [row], Ct);

        Assert.Equal("SND-CONTEXT-004", proposed.Error.Code);
        Assert.Equal(rows, await Count("SELECT count(*) FROM map_override"));
        Assert.Equal(0L, await Count("SELECT count(*) FROM proposal_run"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_flip_whose_building_version_was_swept_changes_nothing()
    {
        var store = new SqliteGraphStore(_database, _settings);
        var first = (await store.SaveCurrent(SampleMap.Build(), SampleMap.At, Ct)).Value;
        var overrides = (await store.Overrides(Ct)).Value.Count;
        var late = SampleMap.Build(" (late)");
        late = late with { Overrides = [new MapOverride(OverrideAction.Delete, NodeKey.From("feature:x"), "avery", SampleMap.At)] };

        var flipped = await new GraphWrites((await _database.Writable(Ct)).Value, 500).Flip(late, version: 99, Ct);

        Assert.Contains("another import removed this one", flipped.Error.Message, StringComparison.Ordinal);
        Assert.Equal(first.Number, (await store.Current(Ct)).Value?.Number);
        Assert.Equal(overrides, (await store.Overrides(Ct)).Value.Count);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_building_version_left_by_a_crash_is_swept_by_the_next_save()
    {
        var store = new SqliteGraphStore(_database, _settings);
        _ = await store.SaveCurrent(SampleMap.Build(), SampleMap.At, Ct);
        await Execute("INSERT INTO map_version (repo, key_version, created, status) VALUES ('aw-split-panes', 1, '2026-07-15T10:00:00Z', 'building')");

        _ = await store.SaveCurrent(SampleMap.Build(" (2)"), SampleMap.At, Ct);

        Assert.Equal(0L, await Count("SELECT count(*) FROM map_version WHERE status = 'building'"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_deletion_that_fails_keeps_the_versions_before_it_gone_and_finishes_the_failed_one_later()
    {
        var store = new SqliteGraphStore(_database, _settings);
        var v1 = (await store.SaveCurrent(SampleMap.Build(" (1)"), SampleMap.At, Ct)).Value;
        var v2 = (await store.SaveCurrent(SampleMap.Build(" (2)"), SampleMap.At, Ct)).Value;
        var v3 = (await store.SaveCurrent(SampleMap.Build(" (3)"), SampleMap.At, Ct)).Value;
        await Execute(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"CREATE TRIGGER refuse_second_delete BEFORE DELETE ON map_version WHEN OLD.id = {v2.Number} BEGIN SELECT RAISE(ABORT, 'stop on second version'); END"));

        var deleted = await store.Delete([v1.Number, v2.Number], Ct);

        Assert.Equal("SND-CONTEXT-004", deleted.Error.Code);
        var remaining = (await store.Versions(Ct)).Value.Select(static v => v.Number).Order().ToList();
        Assert.Equal([v3.Number], remaining);   // the second one left every read before its rows went
        Assert.Equal(1L, await Count("SELECT count(*) FROM map_version WHERE status = 'building'"));
        await Execute("DROP TRIGGER refuse_second_delete");
        Assert.Equal(1, (await store.Delete([], Ct)).Value);
        Assert.Equal(0L, await Count("SELECT count(*) FROM map_version WHERE status = 'building'"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_S1A_store_upgrades_to_the_graph_tables_and_keeps_its_rows()
    {
        var connections = new SqliteConnectionFactory(new SqliteOptions(_settings.DatabasePath));
        Directory.CreateDirectory(_settings.Home);
        Assert.True((await new MigrationRunner(connections, new FakeTimeProvider()).Migrate(ContextDatabase.Migrations, Ct, targetVersion: 1)).IsSuccess);
        await Execute("INSERT INTO source_cursor (source, repo, cursor) VALUES ('repo-docs', 'aw-split-panes', 'a41b07d')", migrate: false);
        var store = new SqliteGraphStore(_database, _settings);

        Assert.Null((await store.Current(Ct)).Value);   // a 0001 store has no map, and the read didn't migrate it
        Assert.Equal(0L, await Count("SELECT count(*) FROM sqlite_master WHERE name = 'map_version'", migrate: false));
        var saved = await store.SaveCurrent(SampleMap.Build(), SampleMap.At, Ct);

        Assert.True(saved.IsSuccess);
        Assert.Equal(1L, await Count("SELECT count(*) FROM source_cursor WHERE cursor = 'a41b07d'"));
        Assert.True(File.Exists(_settings.DatabasePath + ".bak-v1"));
    }

    private async Task<long> Count(string sql, bool migrate = true)
    {
        var sessions = migrate ? (await _database.Writable(Ct)).Value : _database.Sessions;
        await using var read = (await sessions.BeginRead(Ct)).Value;
        return (await SqliteQueries.One(read, new SqlStatement(sql), new LongMapper(), Ct)).Value;
    }

    private async Task Execute(string sql, bool migrate = true)
    {
        var sessions = migrate ? (await _database.Writable(Ct)).Value : _database.Sessions;
        await using var session = (await sessions.BeginSession(Ct)).Value;
        Assert.True((await SqliteQueries.Execute(session, new SqlStatement(sql), Ct)).IsSuccess);
        Assert.True((await session.Commit(Ct)).IsSuccess);
    }

    private sealed class LongMapper : IRowMapper<long>
    {
        public long Map(Microsoft.Data.Sqlite.SqliteDataReader reader) => reader.GetInt64(0);
    }
}
