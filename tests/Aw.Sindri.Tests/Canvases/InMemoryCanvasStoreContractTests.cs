using Aw.Kernel.Testing;
using Aw.Sindri.Core.Canvases;
using Aw.Sindri.Testing.Canvases;

namespace Aw.Sindri.Tests.Canvases;

[Lane(TestLane.Unit)]
public sealed class InMemoryCanvasStoreContractTests : CanvasStoreContract
{
    protected override ICanvasStore Create() => new InMemoryCanvasStore();
}
