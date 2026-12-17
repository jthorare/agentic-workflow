using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Records;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>The filter choices' store contract against the real store on a temp context.db, and migration 0039 that adds its tables (issue 5257).</summary>
[Trait("Lane", "integration")]
public sealed class SqliteLinearChoicesStoreContractTests : LinearChoicesStoreContract<ILinearLookupStore>, IDisposable
{
    private readonly List<RecordStoreWorld> _worlds = [];

    public void Dispose()
    {
        foreach (var world in _worlds)
        {
            world.Dispose();
        }
    }

    protected override ILinearLookupStore Create() => new SqliteLinearLookupStore(World().Database);

    [Fact]
    public async Task Migration_0039_adds_the_project_initiative_and_part_tables()
    {
        var world = World();

        await world.Migrate();

        Assert.Contains("0039 s1l_linear_initiatives", ContextDatabase.Migrations.Select(static m => string.Create(CultureInfo.InvariantCulture, $"{m.Version:D4} {m.Name}")), StringComparer.Ordinal);
        Assert.Equal(5, world.Count("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('linear_project', 'linear_project_team', 'linear_initiative', 'linear_initiative_project', 'linear_lookup_part')"));
    }

    private RecordStoreWorld World()
    {
        var world = new RecordStoreWorld();
        _worlds.Add(world);
        return world;
    }
}
