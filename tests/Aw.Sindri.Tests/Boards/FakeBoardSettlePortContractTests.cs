using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fake settle port honours the same contract as the real one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeBoardSettlePortContractTests : BoardSettlePortContract
{
    protected override ValueTask<BoardSettleFixture> Create(BoardSettleCase seed)
    {
        var port = new FakeBoardSettlePort();
        var card = BoardCardId.From("card-a");
        port.Put(card, seed);
        return ValueTask.FromResult(new BoardSettleFixture(port, CardGateRig.Run(1), card, FakeBoardSettlePort.LastColumn));
    }
}
