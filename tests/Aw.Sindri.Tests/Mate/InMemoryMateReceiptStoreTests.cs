using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

[Lane(TestLane.Unit)]
public sealed class InMemoryMateReceiptStoreTests : MateReceiptStoreContract
{
    private readonly InMemoryMateReceiptStore _store = new();

    protected override IMateReceiptStore Open() => _store;
}
