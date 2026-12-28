using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The live waker honours the wake contract (issue 5979).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerContractTests : BoardWakePortContract, IDisposable
{
    private BoardWakeRig? _rig;

    public void Dispose() => _rig?.Dispose();

    protected override async ValueTask<BoardWakeFixture> Create(BoardWakeCase seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var rig = _rig = await BoardWakeRig.Start();
        BoardCardId? card = seed.HasCard ? await rig.Card() : null;
        if (card is { } held && seed.AgentRunning)
        {
            await rig.LinkedAgent(held);
        }

        if (card is { } off && seed.HandsOff)
        {
            await rig.HandsOff(off);
        }

        return new BoardWakeFixture(rig.Waker(), new BoardWakeAsk(await rig.EventRun(), NodeId.From("wake"), BoardWakeRig.Pr, BoardWakeRig.Sha), card);
    }
}
