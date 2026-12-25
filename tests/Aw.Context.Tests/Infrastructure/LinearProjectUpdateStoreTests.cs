using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Records;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>Migration 0038 (boards spec D5): the project update table and the comment table's parent column. The store's behaviour is <see cref="SqliteLinearProjectUpdateStoreContractTests"/>.</summary>
public sealed class LinearProjectUpdateStoreTests : IDisposable
{
    private readonly RecordStoreWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task Migration_0038_adds_the_parent_column_and_the_update_table()
    {
        await _world.Migrate();

        Assert.Equal("0038", ContextDatabase.Migrations[37].Version.ToString("D4", CultureInfo.InvariantCulture));
        Assert.Equal(1, _world.Count("SELECT count(*) FROM pragma_table_info('linear_comment') WHERE name = 'parent_id'"));
        Assert.Equal(1, _world.Count("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'linear_project_update'"));
    }

    private void SeedUpdate() => _world.Sql("INSERT INTO linear_project_update (id, project_id, health, body, author_id, created_at) VALUES ('u1', 'p1', 'onTrack', 'Fine', 'usr1', '2026-12-15T10:00:00Z')");

    /// <summary>Guards the extra statement in <c language="text">RecordSql.Purge</c>: the update rows hang on no source_record row, so only that statement removes them.</summary>
    [Fact, Trait("Lane", "integration")]
    public async Task A_purge_of_the_linear_projects_source_removes_the_project_updates()
    {
        await _world.Migrate();
        SeedUpdate();

        _ = await _world.Store.Purge(LinearSourceIds.Projects, TestContext.Current.CancellationToken);

        Assert.Equal(0, _world.Count("SELECT count(*) FROM linear_project_update"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_purge_of_another_source_keeps_the_project_updates()
    {
        await _world.Migrate();
        SeedUpdate();

        _ = await _world.Store.Purge(RecordSamples.Linear, TestContext.Current.CancellationToken);

        Assert.Equal(1, _world.Count("SELECT count(*) FROM linear_project_update"));
    }
}
