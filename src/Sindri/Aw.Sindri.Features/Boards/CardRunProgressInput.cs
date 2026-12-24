using Aw.Sindri.Core.Graph;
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
    ILaunchFiles? LaunchFiles,
    LaunchLiveness? Liveness,
    bool Active,
    bool Waiting)
{
    internal string? LaunchNode => Launch?.Step.Node is { Length: > 0 } node ? node : null;

    internal DateTimeOffset? FallbackStartedAt =>
        CardRunProgress.ValidTime(Launch?.OutcomeAt)
        ?? CardRunProgress.ValidTime(Launch?.RequestedAt)
        ?? CardRunProgress.ValidTime(Run.StartedAt);
}
