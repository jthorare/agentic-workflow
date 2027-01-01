using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// A 'run_workflow' wait longer than one pass (issue 6979): the block answers that the called run is still open, and the workflow runs it again. Running it again starts nothing
/// (one node, one called run). Passes are counted, not the clock: a computer that slept costs at most the pass it slept in.
/// </summary>
internal static class RunWorkflowWait
{
    /// <summary>The first part of the Temporal patch id of a cut first pass, one id per node and item (<see cref="PatchOf"/>).</summary>
    internal const string Patch = "graph-run-workflow-passes-1";

    private const int MaxCutPasses = 5;

    /// <summary>The node's outcome after its first pass: a 'run_workflow' whose called run is still open goes on in passes, every other outcome stands.</summary>
    /// <param name="node">The node.</param>
    /// <param name="first">The first pass.</param>
    /// <param name="again">Runs the block once more; null when the pass was cut.</param>
    /// <returns>The node's outcome.</returns>
    // why: no patch: no earlier build answered 'stillOpen', so no old history gets here
    internal static Task<GraphBlockOutcome> After(GraphNode node, GraphBlockOutcome first, Func<Task<GraphBlockOutcome?>> again) =>
        IsRunWorkflow(node) && Open(first) is not null ? Passes(first, again) : Task.FromResult(first);

    /// <summary>Whether the first pass was cut and the node waits on in passes.</summary>
    /// <param name="node">The node.</param>
    /// <param name="item">The loop item, 0 outside a loop.</param>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a 'run_workflow' that ran past its time limit or that the worker stopped under.</returns>
    // @removeAfter 2027-03-31: Archived cut and waiting children predate per-item passes.
    internal static bool CutFirst(GraphNode node, int item, ActivityFailureException failure) => (Cut(failure) || Stopped(failure)) && IsRunWorkflow(node) && Workflow.Patched(PatchOf(Patch, node, item));

    /// <summary>Whether the worker stopped while the activity ran, as at a restart of Sindri.</summary>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a stopped worker.</returns>
    // why: running the block again starts nothing, so a wait can go on; a 'command_gate' must not ask this
    internal static bool Stopped(ActivityFailureException failure) => failure.InnerException is ApplicationFailureException application && string.Equals(application.ErrorType, "WorkerShutdown", StringComparison.Ordinal);

    /// <summary>The patch id of one node run.</summary>
    /// <param name="patch">What the patch is for.</param>
    /// <param name="node">The node.</param>
    /// <param name="item">The loop item, 0 outside a loop.</param>
    /// <returns>The id.</returns>
    // why: Temporal keeps the first answer of an id for the whole execution; one id for the run would give a cut after an update the answer of a cut before it
    internal static string PatchOf(string patch, GraphNode node, int item) => string.Create(CultureInfo.InvariantCulture, $"{patch}:{node.Id.Value}:{item}");

    private static bool IsRunWorkflow(GraphNode node) => string.Equals(node.Type, RunWorkflowBlock.TypeName, StringComparison.Ordinal);

    /// <summary>Whether the activity ran past its time limit, so it has no answer.</summary>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a time limit.</returns>
    internal static bool Cut(ActivityFailureException failure) => failure.InnerException is TimeoutFailureException;

    /// <summary>Whether a later pass that the worker stopped under is run again.</summary>
    /// <param name="node">The node.</param>
    /// <param name="item">The loop item, 0 outside a loop.</param>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True for a stopped worker.</returns>
    // @removeAfter 2027-03-31: Archived stopped children predate the additional pass.
    internal static bool RunAgain(GraphNode node, int item, ActivityFailureException failure) => Stopped(failure) && Workflow.Patched(PatchOf(Patch + "-stopped", node, item));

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
