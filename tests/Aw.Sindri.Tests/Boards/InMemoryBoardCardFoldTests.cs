using Aw.Kernel.Testing;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The card fold over the in-memory views store.</summary>
[Lane(TestLane.Unit)]
public sealed class InMemoryBoardCardFoldTests : BoardCardFoldContract
{
    protected override (IViewStore Store, IViewReader Reader) Create()
    {
        var store = new InMemoryViewStore(SliceHarness.Json);
        return (store, store);
    }
}
