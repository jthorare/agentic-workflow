using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fake Linear state port honours the same contract as the real one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeLinearStatePortContractTests : LinearStatePortContract
{
    private readonly FakeLinearStatePort _port = new();

    protected override string InLinear => _port.InLinear;

    protected override int Sent => _port.Sent;

    protected override ValueTask<ILinearStatePort> Create() => ValueTask.FromResult<ILinearStatePort>(_port);

    protected override ValueTask<WorkflowRunId> Bound(bool handsOff)
    {
        _ = _port.Bind(CardGateRig.Run(1), handsOff);
        return ValueTask.FromResult(CardGateRig.Run(1));
    }

    protected override ValueTask<WorkflowRunId> Unbound() => ValueTask.FromResult(CardGateRig.Run(2));

    protected override void ChangedInLinear(string state) => _port.InLinear = state;
}
