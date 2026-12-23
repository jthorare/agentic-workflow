using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fake wake port honours the same contract as the real one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeBoardWakePortContractTests : BoardWakePortContract
{
    protected override ValueTask<BoardWakeFixture> Create(BoardWakeCase seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var port = new FakeBoardWakePort();
        BoardCardId? card = seed.HasCard ? BoardCardId.From("card-a") : null;
        if (card is { } held)
        {
            port.Put("acme/api#42", held, seed);
        }

        return ValueTask.FromResult(new BoardWakeFixture(port, new BoardWakeAsk(CardGateRig.Run(1), NodeId.From("wake"), "acme/api#42", "abc1234"), card));
    }
}
