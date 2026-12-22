using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The test version of <see cref="ILinearStatePort"/> (see <see cref="GraphFence"/>): a test run reads no card, records the move and sends nothing to Linear.</summary>
/// <param name="live">The live port.</param>
internal sealed class FencedLinearState(ILinearStatePort live) : ILinearStatePort
{
    public ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        if (!GraphTestRecorder.Active)
        {
            return live.Move(move, cancellationToken);
        }

        GraphTestRecorder.Record($"would have: move the card's Linear issue to '{move.State}'");
        return ValueTask.FromResult<Result<LinearStateMoved>>(new LinearStateMoved("(test)", move.State, Moved: true, SeenState: "(test)"));
    }
}
