using System.Globalization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.NeedsYou;

/// <summary>The ids of an instance's needs-you rows, the one place their prefixes are spelled. They live here, not on <see cref="NeedsYouRowId"/>, so Core.Ids takes no engine type (ARCH-CYCLE-001).</summary>
public static class NeedsYouRowIds
{
    /// <summary>The 'desk:' row of the instance at <paramref name="address"/>: an open desk task, a root's or a child's.</summary>
    /// <param name="address">The instance's address.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId Desk(InstanceAddress address) => NeedsYouRowId.From("desk:" + WorkflowInstanceId.Of(address).Value);

    /// <summary>The 'park:' row of the root instance at <paramref name="root"/>: its park or escalation, or its deepest parked descendant.</summary>
    /// <param name="root">The root instance's address.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId Park(InstanceAddress root) => NeedsYouRowId.From("park:" + WorkflowInstanceId.Of(root).Value);

    /// <summary>The 'takeover:' row of the instance at <paramref name="address"/>: a takeover that went idle.</summary>
    /// <param name="address">The instance's address.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId Takeover(InstanceAddress address) => NeedsYouRowId.From("takeover:" + WorkflowInstanceId.Of(address).Value);

    /// <summary>The row id of a graph 'notify' node's note: one row per run and node, and per item for a node in a 'for_each' body.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The notify node.</param>
    /// <param name="item">The item's position inside the loop (counted from 1), or 0 for a node outside a loop; the id of such a node has no item part.</param>
    /// <returns>The id.</returns>
    public static NeedsYouRowId WorkflowNotify(WorkflowRunId run, NodeId node, int item = 0) => NeedsYouRowId.From($"workflow-notify:{run.Value}:{node.Value}" + ItemPart(item));

    /// <summary>The row id of an agent node's waiting line (issue 6245), one per item inside a loop: apart from a 'notify' node's note, so clearing it never takes one of those.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="item">The 'for_each' item the agent works on, counted from 1; 0 outside a loop, whose id has no item part.</param>
    /// <returns>The id.</returns>
    public static NeedsYouRowId WorkflowWaiting(WorkflowRunId run, NodeId node, int item = 0) =>
        NeedsYouRowId.From($"workflow-waiting:{run.Value}:{node.Value}" + ItemPart(item));

    /// <summary>The row id of a failed run: one row per run.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The id.</returns>
    public static NeedsYouRowId RunFailed(WorkflowRunId run) => NeedsYouRowId.From("run-failed:" + run.Value);

    /// <summary>The row id of a graph 'ask_owner' node's question: one row per run and node, and per item for a node in a 'for_each' body.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The item's position inside the loop (counted from 1), or null for a node outside a loop; the id of such a node has no item part.</param>
    /// <returns>The id.</returns>
    public static NeedsYouRowId WorkflowQuestion(WorkflowRunId run, NodeId node, int? item = null) =>
        NeedsYouRowId.From($"question:{run.Value}:{node.Value}" + (item is { } at ? ":" + at.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty));

    /// <summary>The 'agent-asks:' row of a card whose agent waits for an answer: one row per card.</summary>
    /// <param name="card">The card.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId AgentAsks(BoardCardId card) => NeedsYouRowId.From("agent-asks:" + card.Value);

    /// <summary>The 'card-stopped:' row of a card that Auto-move stopped: one row per card.</summary>
    /// <param name="card">The card.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId CardStopped(BoardCardId card) => NeedsYouRowId.From("card-stopped:" + card.Value);

    internal const string AgentBackPrefix = "agent-back:";

    /// <summary>The 'agent-back:' row of a lost launch whose agent reports again.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The row id.</returns>
    public static NeedsYouRowId AgentBack(LaunchId launch) => NeedsYouRowId.From(AgentBackPrefix + launch.Value);

    private static string ItemPart(int item) => item > 0 ? ":" + item.ToString(CultureInfo.InvariantCulture) : string.Empty;
}
