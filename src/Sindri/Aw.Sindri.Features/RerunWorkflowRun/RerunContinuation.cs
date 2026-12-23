using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>Says whether an interrupted or lost agent step may continue in its earlier worktree, and what the new run is told about it.</summary>
/// <param name="runs">The source run's node runs and the runs in flight.</param>
/// <param name="guard">Says whether a step's earlier session and worktree are free; without it a continue is refused.</param>
/// <param name="sessions">The launches view, to see that the earlier launch ended.</param>
internal sealed class RerunContinuation(IWorkflowRunStore runs, IContinuationGuard? guard = null, ILaunchViews? sessions = null)
{
    // why: the continuation puts a new agent in the old worktree, so it starts only when the step stopped from outside, its session is provably gone and no other continuation of it runs
    internal async ValueTask<Result<JsonObject>> Check(WorkflowRun source, GraphSpec spec, string fromNode, CancellationToken cancellationToken)
    {
        var from = NodeId.From(fromNode);
        if (spec.Nodes.First(n => n.Id == from).Type is not ("run_agent" or "run_skill"))
        {
            return SindriErrors.GraphContinueRefused.With($"'{fromNode}' is not an agent step");
        }

        var stopped = await Stopped(source, from, fromNode, cancellationToken).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return stopped.Error;
        }

        var launch = NodeRunAddress.Of(source.Id, from).Launch();
        if (sessions is null || await sessions.Get(launch, cancellationToken).ConfigureAwait(false) is not { IsSuccess: true } view || view.Value?.Ended is null)
        {
            return SindriErrors.GraphContinueRefused.With($"the end of {launch.Value} isn't recorded, so its agent may still run");
        }

        var origin = WorkflowRunId.From(RerunTrigger.OriginOf(source, fromNode));
        return await Occupied(source, origin, fromNode, cancellationToken).ConfigureAwait(false) is { } refused
            ? refused
            : new JsonObject { ["origin"] = origin.Value, ["previous"] = stopped.Value };
    }

    // why: another run that continues the step, or the earlier session itself, may still hold the worktree
    private async ValueTask<Error?> Occupied(WorkflowRun source, WorkflowRunId origin, string fromNode, CancellationToken cancellationToken)
    {
        var inFlight = await runs.InFlight(source.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (inFlight.IsError)
        {
            return inFlight.Error;
        }

        if (inFlight.Value.FirstOrDefault(r => RerunTrigger.Continues(r, origin, fromNode)) is { } other)
        {
            return SindriErrors.GraphContinueRefused.With($"'{other.Id.Value}' already continues '{fromNode}'");
        }

        var from = NodeId.From(fromNode);
        var busy = guard is null ? "this build can't check for the earlier session" : await guard.Refusal(NodeRunAddress.Of(source.Id, from).Launch(), NodeRunAddress.Of(origin, from), cancellationToken).ConfigureAwait(false);
        return busy is null ? null : SindriErrors.GraphContinueRefused.With(busy);
    }

    // the step's error, when the step was stopped from outside
    private async ValueTask<Result<string>> Stopped(WorkflowRun source, NodeId from, string fromNode, CancellationToken cancellationToken)
    {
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
