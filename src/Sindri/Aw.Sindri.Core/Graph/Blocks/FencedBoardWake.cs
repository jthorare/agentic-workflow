using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The test version of <see cref="IBoardWakePort"/> (issue 5979): a test run tells no agent and starts none.</summary>
/// <param name="live">The live port.</param>
internal sealed class FencedBoardWake(IBoardWakePort live) : IBoardWakePort
{
    public ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken)
    {
        if (!GraphTestRecorder.Active)
        {
            return live.Wake(ask, cancellationToken);
        }

        GraphTestRecorder.Record($"would have: wake the agent of the card of PR '{ask.Pr}'");
        return ValueTask.FromResult<Result<BoardWoken>>(new BoardWoken(BoardWakeBranch.Skip, Card: null, "a test run wakes nobody"));
    }
}
