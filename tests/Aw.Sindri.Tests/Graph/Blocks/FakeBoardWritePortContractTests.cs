using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Runs <see cref="BoardWritePortContract"/> against <see cref="FakeBoardWritePort"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeBoardWritePortContractTests : BoardWritePortContract
{
    protected override ValueTask<(IBoardWritePort Port, Func<BoardCardId, ValueTask> MarkHandsOff)> Create()
    {
        var fake = new FakeBoardWritePort();
        return ValueTask.FromResult<(IBoardWritePort, Func<BoardCardId, ValueTask>)>((fake, Mark));

        ValueTask Mark(BoardCardId card)
        {
            fake.SetHandsOff(card, handsOff: true);
            return ValueTask.CompletedTask;
        }
    }
}
