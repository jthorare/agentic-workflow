using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The real port (the card gate, the run rows and the issue sheet's edit handler) honours the contract.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearStateMoverContractTests : LinearStatePortContract
{
    private LinearStateRig? _rig;

    protected override string InLinear => LinearStateRig.Name(Rig.InLinear);

    protected override int Sent => Rig.Sent;

    // why: every case calls Create first
    private LinearStateRig Rig => _rig!;

    protected override async ValueTask<ILinearStatePort> Create()
    {
        _rig = await LinearStateRig.Start();
        return _rig.Mover();
    }

    protected override async ValueTask<WorkflowRunId> Bound(bool handsOff)
    {
        var card = await Rig.Card();
        if (handsOff)
        {
            _ = (await Rig.HandsOff(card)).Value;
        }

        return await Rig.RunFor(card);
    }

    protected override async ValueTask<WorkflowRunId> Unbound() => await Rig.RunFor(card: null);

    protected override void ChangedInLinear(string state) => Rig.ChangedInLinear(LinearStateRig.Named(state));
}
