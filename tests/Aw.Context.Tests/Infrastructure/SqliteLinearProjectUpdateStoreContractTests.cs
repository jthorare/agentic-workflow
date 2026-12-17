using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Testing.Records;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>The project update store contract against the real store on a temp context.db (migration 0038): what the in-memory fake promises, SQLite keeps.</summary>
[Trait("Lane", "integration")]
public sealed class SqliteLinearProjectUpdateStoreContractTests : LinearProjectUpdateStoreContract<ILinearProjectUpdateStore>, IDisposable
{
    private readonly List<RecordStoreWorld> _worlds = [];

    public void Dispose()
    {
        foreach (var world in _worlds)
        {
            world.Dispose();
        }
    }

    protected override ILinearProjectUpdateStore Create()
    {
        var world = new RecordStoreWorld();
        _worlds.Add(world);
        return new SqliteLinearProjectUpdateStore(world.Database);
    }
}
