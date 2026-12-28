using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.Graph.Rerun;

/// <summary>Which steps of a re-run were copied from its source run (#4785), worked out again from stored data: the re-run's trigger names the source run and the chosen step, and <see cref="RerunPlan.Restored"/> on the source's rows gives the same answer the start gave.</summary>
public static class RestoredSteps
{
    private static readonly HashSet<NodeId> _empty = [];

    /// <summary>The steps the run took from its source run; empty for a run that is not a re-run, or when the source, its rows or the chosen step can't be read.</summary>
    /// <param name="runs">The run store.</param>
    /// <param name="run">The run being read.</param>
    /// <param name="spec">The graph the run walked; null when the store can't give it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The node ids.</returns>
    public static async ValueTask<IReadOnlySet<NodeId>> Of(IWorkflowRunStore runs, WorkflowRun run, GraphSpec? spec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(run);
        if (spec is null || Trigger(run.Trigger) is not { } trigger || !WorkflowRunId.TryFrom(trigger.Of, out var source) || !NodeId.TryFrom(trigger.From, out var from))
        {
            return _empty;
        }

        var rows = await runs.NodeRuns(source, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return _empty;
        }

        HashSet<NodeId> copied = [.. RerunPlan.Restored(spec, from, rows.Value)];
        return copied;
    }

    /// <summary>The run a re-run was started from, or null.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The source run.</returns>
    public static WorkflowRunId? Source(WorkflowRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Trigger(run.Trigger) is { } trigger && WorkflowRunId.TryFrom(trigger.Of, out var source) ? source : null;
    }

    private static (string Of, string From)? Trigger(string stored)
    {
        try
        {
            var node = JsonNode.Parse(stored) as JsonObject;
            return string.Equals(node?["kind"]?.ToString(), "rerun", StringComparison.Ordinal) && node?["of"]?.ToString() is { } of && node["fromNode"]?.ToString() is { } from ? (of, from) : null;
        }
        catch (System.Text.Json.JsonException)   // boundary: a stored trigger that is not JSON is no re-run
        {
            return null;
        }
    }
}
