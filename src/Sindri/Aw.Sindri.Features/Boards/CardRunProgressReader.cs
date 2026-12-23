using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Loads workflow node runs, revision specs, and live launch heartbeats for <see cref="CardRuns"/> without bloating <see cref="GetBoardsService"/>'s constructor.</summary>
/// <param name="liveness">In-memory launch heartbeats for active session liveness timestamps, when wired.</param>
/// <param name="workflowRuns">Workflow node-run store for live step progress, when wired.</param>
/// <param name="workflows">Workflow revision store for step titles and pending steps, when wired.</param>
/// <param name="clock">The read time for progress; the system clock when not wired.</param>
internal sealed class CardRunProgressReader(
    LaunchLiveness? liveness = null,
    IWorkflowRunStore? workflowRuns = null,
    IWorkflowStore? workflows = null,
    TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    internal DateTimeOffset Now => _clock.GetUtcNow();

    internal LaunchLiveness? Liveness { get; } = liveness;

    internal async ValueTask<CardRunStepLookup> Load(IEnumerable<WorkflowRunRow> runs, CancellationToken cancellationToken)
    {
        var nodeRunsByRun = new Dictionary<string, IReadOnlyList<NodeRun>>(StringComparer.Ordinal);
        var specsByRevision = new Dictionary<(WorkflowId Workflow, int Revision), GraphSpec?>();
        if (workflowRuns is null && workflows is null)
        {
            return new CardRunStepLookup(nodeRunsByRun, specsByRevision);
        }

        foreach (var run in runs)
        {
            await LoadRun(run, nodeRunsByRun, specsByRevision, cancellationToken).ConfigureAwait(false);
        }

        return new CardRunStepLookup(nodeRunsByRun, specsByRevision);
    }

    private async ValueTask LoadRun(
        WorkflowRunRow run,
        Dictionary<string, IReadOnlyList<NodeRun>> nodeRunsByRun,
        Dictionary<(WorkflowId Workflow, int Revision), GraphSpec?> specsByRevision,
        CancellationToken cancellationToken)
    {
        if (workflowRuns is not null && !nodeRunsByRun.ContainsKey(run.Id.Value))
        {
            var nodes = await workflowRuns.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
            nodeRunsByRun[run.Id.Value] = nodes.IsError ? [] : nodes.Value;
        }

        if (workflows is not null && !specsByRevision.ContainsKey((run.WorkflowId, run.Revision)))
        {
            var revision = await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
            specsByRevision[(run.WorkflowId, run.Revision)] = revision.IsError ? null : revision.Value.Spec;
        }
    }
}
