using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Inputs for enriching one card's <see cref="Core.Boards.BoardCardRunSummary"/> with live step progress and heartbeat data.</summary>
internal sealed record CardRunProgressInput(
    WorkflowRunRow Run,
    GraphSpec? Spec,
    IReadOnlyList<NodeRun> NodeRuns,
    LaunchRow? Launch,
    ILaunchSignals? LaunchFiles,
    LaunchLiveness? Liveness,
    bool Active,
    bool Waiting)
{
    internal string? LaunchNode => Launch?.Step.Node is { Length: > 0 } node ? node : null;

    internal DateTimeOffset? FallbackStartedAt =>
        CardRunProgress.ValidTime(Launch?.OutcomeAt)
        ?? CardRunProgress.ValidTime(Launch?.RequestedAt)
        ?? CardRunProgress.ValidTime(Run.StartedAt);
    // every step the run is at only waits on a clock or on a pull request
    internal bool OnlyWaits
    {
        get
        {
            var at = NodeRuns.Where(static r => r.Status is NodeRunStatus.Running or NodeRunStatus.Waiting).ToList();
            return at.Count > 0 && at.TrueForAll(r => Waits(Spec?.Nodes.FirstOrDefault(n => n.Id == r.NodeId)?.Type));
        }
    }
    private static bool Waits(string? type) => string.Equals(type, "wait", StringComparison.Ordinal) || string.Equals(type, PrWaitBlock.TypeName, StringComparison.Ordinal);
}
