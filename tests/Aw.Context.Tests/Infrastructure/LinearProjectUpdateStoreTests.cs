using System.Globalization;
using Aw.Context.Infrastructure.Store;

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
}
