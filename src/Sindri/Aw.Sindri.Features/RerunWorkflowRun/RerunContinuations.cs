using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>Whether a re-run may continue an interrupted agent step in its old worktree, and what it carries over.</summary>
/// <param name="runs">The source run's node runs and the runs in flight.</param>
/// <param name="guard">Says whether a step's earlier session and worktree are free; without it a continue is refused.</param>
/// <param name="sessions">The launches view, to see that the earlier launch ended.</param>
internal sealed class RerunContinuations(IWorkflowRunStore runs, IContinuationGuard? guard = null, ILaunchViews? sessions = null)
{
    // why: the continuation puts a new agent in the old worktree, so it starts only when the step stopped from outside, its session is provably gone and no other continuation of it runs
    /// <summary>The trigger's "continue" object, or the refusal.</summary>
    /// <param name="source">The source run.</param>
    /// <param name="spec">Its revision.</param>
    /// <param name="fromNode">The step to continue.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>What the new run carries over.</returns>
    internal async ValueTask<Result<JsonObject>> Of(WorkflowRun source, GraphSpec spec, string fromNode, CancellationToken cancellationToken)
    {
        var interrupted = await Interruption(source, spec, fromNode, cancellationToken).ConfigureAwait(false);
        if (interrupted.IsError)
        {
            return interrupted.Error;
        }

        var launch = NodeRunAddress.Of(source.Id, NodeId.From(fromNode)).Launch();
        if (sessions is null || await sessions.Get(launch, cancellationToken).ConfigureAwait(false) is not { IsSuccess: true } view || view.Value?.Ended is null)
        {
            return SindriErrors.GraphContinueRefused.With($"the end of {launch.Value} isn't recorded, so its agent may still run");
        }

        var origin = WorkflowRunId.From(RerunTrigger.OriginOf(source, fromNode));
        var inFlight = await runs.InFlight(source.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (inFlight.IsError)
        {
            return inFlight.Error;
        }

        if (inFlight.Value.FirstOrDefault(r => RerunTrigger.Continues(r, origin, fromNode)) is { } other)
        {
            return SindriErrors.GraphContinueRefused.With($"'{other.Id.Value}' already continues '{fromNode}'");
        }

        var busy = guard is null ? "this build can't check for the earlier session" : await guard.Refusal(launch, NodeRunAddress.Of(origin, NodeId.From(fromNode)), cancellationToken).ConfigureAwait(false);
        return busy is null
            ? new JsonObject { ["origin"] = origin.Value, ["previous"] = interrupted.Value }
            : SindriErrors.GraphContinueRefused.With(busy);
    }

    // the error of the agent step that was interrupted or lost
    private async ValueTask<Result<string>> Interruption(WorkflowRun source, GraphSpec spec, string fromNode, CancellationToken cancellationToken)
    {
        var from = NodeId.From(fromNode);
        if (spec.Nodes.First(n => n.Id == from).Type is not ("run_agent" or "run_skill"))
        {
            return SindriErrors.GraphContinueRefused.With($"'{fromNode}' is not an agent step");
        }

        var rows = await runs.NodeRuns(source.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var row = rows.Value.FirstOrDefault(r => r.NodeId == from && r.ItemIndex == 0);
        return row is { Status: NodeRunStatus.Failed, Error: { } error } && (error.StartsWith("interrupted:", StringComparison.Ordinal) || error.StartsWith("lost:", StringComparison.Ordinal))
            ? error
            : SindriErrors.GraphContinueRefused.With($"'{fromNode}' was not interrupted or lost in '{source.Id.Value}'");
    }
}
