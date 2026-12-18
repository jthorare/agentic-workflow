using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Board and aw-meta test-run fence wrappers (continued from <see cref="GraphFence"/>).</summary>
public static partial class GraphFence
{
    /// <summary>Wraps the aw-meta gate port: a merge-check runs for real (it only reads), a gate-run and a merge-run are recorded and answer a pass.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IMetaGatePort MetaGate(IMetaGatePort live) => new FencedMetaGate(live);

    /// <summary>Wraps the settle port: a test run removes no worktree and moves no card.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IBoardSettlePort BoardSettle(IBoardSettlePort live) => new FencedBoardSettle(live);

    private sealed class FencedBoardSettle(IBoardSettlePort live) : IBoardSettlePort
    {
        public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.Settle(run, card, cancellationToken);
            }

            GraphTestRecorder.Record($"would have: settle card '{card.Value}' (remove its worktrees, move it to the last column)");
            return Done(new BoardSettled(card, "Done", [], Changed: false));
        }
    }

    private sealed class FencedMetaGate(IMetaGatePort live) : IMetaGatePort
    {
        public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active || ask.Action == MetaGateAction.Check)
            {
                return live.Run(ask, cancellationToken);
            }

            var verb = ask.Action == MetaGateAction.Gate ? "gate-run" : "merge-run";
            var line = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"would have: aw-meta {verb} {ask.Pr} for '{ask.Repo}'");
            GraphTestRecorder.Record(line);
            return Done(new MetaGateVerdict(MetaGateOutcome.Passed, Team: null, line, []));
        }
    }
}
