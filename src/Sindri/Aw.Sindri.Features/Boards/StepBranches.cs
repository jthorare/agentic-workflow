using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The branches that can hold the work of an 'open_draft_pr' node's step (issue 6266), the likeliest first. The launch makes a step's branch from the run that ran the step. A run that was started
/// again from a later step copied the step's result and has no branch of its own, and a run that continues the step works on the first run's branch. So the names follow the run's trigger back:
/// 'of' is the run it was started again from, and 'continue.origin' is the run whose branch a continued step carries on.
/// </summary>
internal static class StepBranches
{
    // why a limit: a chain of runs started again is short; a stored loop must not hold the node forever
    private const int MaxRuns = 16;

    private sealed record Source(WorkflowRunId? Of, string? FromNode, WorkflowRunId? Origin);

    /// <summary>Names the branches, this run's own first.</summary>
    /// <param name="runs">The run store.</param>
    /// <param name="ask">The run, the step and the item.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The branch names; never empty.</returns>
    internal static async ValueTask<IReadOnlyList<string>> Of(IWorkflowRunStore runs, DraftPullAsk ask, CancellationToken cancellationToken)
    {
        List<string> branches = [];
        WorkflowRunId? next = ask.Run;
        for (var seen = 0; next is { } run && seen < MaxRuns; seen++)
        {
            Add(branches, run, ask);
            var stored = await runs.Get(run, cancellationToken).ConfigureAwait(false);
            var source = stored.IsError ? null : Read(stored.Value.Trigger);
            if (source?.Origin is { } origin && string.Equals(source.FromNode, ask.From.Value, StringComparison.Ordinal))
            {
                Add(branches, origin, ask);
            }

            next = source?.Of;
        }

        return branches;
    }

    // why two names inside a for_each: a step of the same loop has a branch per item, and a step from before the loop has one branch
    private static void Add(List<string> branches, WorkflowRunId run, DraftPullAsk ask)
    {
        int[] items = ask.Item > 0 ? [ask.Item, 0] : [0];
        foreach (var branch in items.Select(item => NodeRunAddress.Of(run, ask.From, item).WorkBranch).Where(b => !branches.Contains(b, StringComparer.Ordinal)))
        {
            branches.Add(branch);
        }
    }

    private static Source? Read(string trigger)
    {
        try
        {
            return JsonNode.Parse(trigger) is JsonObject parsed && string.Equals(parsed["kind"]?.ToString(), WorkflowRunNumbers.Rerun, StringComparison.Ordinal)
                ? new Source(Id(parsed["of"]), parsed["fromNode"]?.ToString(), Id((parsed["continue"] as JsonObject)?["origin"]))
                : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no earlier run
        {
            return null;
        }
    }

    private static WorkflowRunId? Id(JsonNode? node) => WorkflowRunId.TryFrom(node?.ToString() ?? string.Empty, out var id) ? id : null;
}
