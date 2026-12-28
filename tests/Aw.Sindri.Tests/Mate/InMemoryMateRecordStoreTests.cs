using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

[Lane(TestLane.Unit)]
public sealed class InMemoryMateRecordStoreTests : MateRecordStoreContract
{
    private readonly InMemoryMateRecordStore _store = new();

    protected override IMateRecordStore Create() => _store;
}
