using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// A 'command_gate' step that was cut at its time limit, mostly because the computer slept (issue 6979). The step leaves by 'failed' with 'interrupted' true,
/// so that a graph can tell this from a command that failed. The command is not started again: it may still be running.
/// </summary>
internal static class CommandGateCut
{
    /// <summary>The first part of the Temporal patch id, one id per node and item: a step that was cut before this failed, and replays so.</summary>
    internal const string Patch = "graph-command-gate-cut-1";

    /// <summary>Whether this failure is a cut 'command_gate' step.</summary>
    /// <param name="node">The node.</param>
    /// <param name="item">The loop item, 0 outside a loop.</param>
    /// <param name="failure">The activity's failure.</param>
    /// <returns>True when the node leaves by 'failed' for it.</returns>
    // why: the patch is asked for only after a cut, so the history of a run without one stays as it was
    internal static bool Applies(GraphNode node, int item, ActivityFailureException failure) =>
        // @removeAfter 2027-03-31: Replay the recorded command cut per node and loop item.
        failure.InnerException is TimeoutFailureException && string.Equals(node.Type, CommandGateBlock.TypeName, StringComparison.Ordinal) && Workflow.Patched(RunWorkflowWait.PatchOf(Patch, node, item));

    /// <summary>Gets why a cut step ended.</summary>
    // why: CutOutputs writes a reason
    internal static string Reason => CommandGateBlock.CutOutputs()["reason"]!.GetValue<string>();

    /// <summary>Whether this is the outcome of a cut 'command_gate' step.</summary>
    /// <param name="node">The node.</param>
    /// <param name="outcome">Its outcome.</param>
    /// <returns>True for <see cref="Outcome"/>.</returns>
    internal static bool Interrupted(GraphNode node, GraphBlockOutcome outcome) =>
        outcome is { Status: NodeRunStatus.Succeeded, Taken: ["failed"], Output: { } output } && string.Equals(node.Type, CommandGateBlock.TypeName, StringComparison.Ordinal)
        && JsonNode.Parse(output) is JsonObject o && o["interrupted"] is JsonValue value && value.TryGetValue<bool>(out var interrupted) && interrupted;

    /// <summary>The node's outcome.</summary>
    /// <returns>Leaves by 'failed'.</returns>
    internal static GraphBlockOutcome Outcome()
    {
        var output = new JsonObject(CommandGateBlock.CutOutputs());
        return new GraphBlockOutcome(NodeRunStatus.Succeeded, Input: null, output.ToJsonString(), ["failed"], Error: null);
    }
}
