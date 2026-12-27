using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// A 'run_workflow' wait longer than one pass (issue 6979): the block answers that the called run is still open, and the workflow runs it again. Running it again starts nothing
/// (one node, one called run). Passes are counted, not the clock: a computer that slept costs at most the pass it slept in.
/// </summary>
internal static class RunWorkflowWait
{
    /// <summary>The name of the Temporal patch: a run that began before this goes on as before.</summary>
    internal const string Patch = "graph-run-workflow-passes-1";

    private const int MaxCutPasses = 5;

    /// <summary>The node's outcome after its first pass: a 'run_workflow' whose called run is still open goes on in passes, every other outcome stands.</summary>
    /// <param name="node">The node.</param>
    /// <param name="first">The first pass.</param>
    /// <param name="again">Runs the block once more; null when the pass was cut.</param>
    /// <returns>The node's outcome.</returns>
    // why: the patch is asked for only when the block says the called run is still open, which no earlier build did: an old history replays as it was
    internal static Task<GraphBlockOutcome> After(GraphNode node, GraphBlockOutcome first, Func<Task<GraphBlockOutcome?>> again) =>
        IsRunWorkflow(node) && Open(first) is not null && Workflow.Patched(Patch) ? Passes(first, again) : Task.FromResult(first);

    /// <summary>Whether the first pass was cut and the node waits on in passes.</summary>
    /// <param name="node">The node.</param>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a 'run_workflow' that ran past its time limit.</returns>
    internal static bool CutFirst(GraphNode node, ActivityFailureException failure) => Cut(failure) && IsRunWorkflow(node) && Workflow.Patched(Patch);

    private static bool IsRunWorkflow(GraphNode node) => string.Equals(node.Type, RunWorkflowBlock.TypeName, StringComparison.Ordinal);

    /// <summary>Whether the activity ran past its time limit, so it has no answer.</summary>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a time limit.</returns>
    internal static bool Cut(ActivityFailureException failure) => failure.InnerException is TimeoutFailureException;

    /// <summary>Runs passes until one has the answer, or the passes that 'waitSeconds' needs are done.</summary>
    /// <param name="first">What the first pass gave; null when it was cut.</param>
    /// <param name="again">Runs the block once more; null when the pass was cut.</param>
    /// <returns>The node's outcome.</returns>
    internal static async Task<GraphBlockOutcome> Passes(GraphBlockOutcome? first, Func<Task<GraphBlockOutcome?>> again)
    {
        var (pass, open, cuts) = (first, 0, 0);
        while (true)
        {
            if (pass is null)
            {
                if (++cuts >= MaxCutPasses)
                {
                    return Failed(input: null, string.Create(CultureInfo.InvariantCulture, $"the wait was cut {MaxCutPasses} times before it had an answer (the called run keeps running)"));
                }
            }
            else
            {
                if (Open(pass) is not { } waits)
                {
                    return pass;
                }

                if (++open >= (waits.Seconds + RunWorkflowBlock.PassSeconds - 1) / RunWorkflowBlock.PassSeconds)
                {
                    return Failed(pass.Input, string.Create(CultureInfo.InvariantCulture, $"the called run {waits.Run} did not end within {waits.Seconds} seconds (it keeps running; fix: raise 'waitSeconds', or leave 'wait' off)"));
                }
            }

            pass = await again().ConfigureAwait(true);
        }
    }

    /// <summary>Whether a pass says that the called run is still open.</summary>
    /// <param name="outcome">The pass.</param>
    /// <returns>The run and the whole wait, or null when the pass is the answer.</returns>
    internal static (string Run, int Seconds)? Open(GraphBlockOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Status == NodeRunStatus.Succeeded && JsonNode.Parse(outcome.Output ?? "{}") is JsonObject o
            && o[RunWorkflowBlock.StillOpenField] is JsonValue open && open.TryGetValue<bool>(out var still) && still
            ? (o["runId"]!.GetValue<string>(), o["waitSeconds"]!.GetValue<int>())   // why: the block writes both with 'stillOpen'
            : null;
    }

    private static GraphBlockOutcome Failed(string? input, string why) => new(NodeRunStatus.Failed, input, Output: null, [], $"{SindriErrors.GraphBlockFailed.Code}: {why}");
}
