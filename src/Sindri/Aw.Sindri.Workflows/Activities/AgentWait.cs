using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The 'run_agent' node a run waits on (PR 7): which one, who holds it and what was reported. The workflow's updates change it and its loop reads it.</summary>
/// <param name="node">The node.</param>
/// <param name="itemIndex">The item's position, 0 for a node that runs once.</param>
/// <param name="launch">Holds the current launch ('LCH-…'): the one box the node's cancel reads, so a follow-up or a continuation is stopped.</param>
internal sealed class AgentWait(NodeId node, int itemIndex, LaunchBox launch)
{
    private readonly LaunchBox _launch = launch;

    /// <summary>The node.</summary>
    public NodeId Node { get; } = node;

    /// <summary>The item's position, 0 for a node that runs once.</summary>
    public int ItemIndex { get; } = itemIndex;

    /// <summary>The launch ('LCH-…').</summary>
    public string Launch
    {
        get => _launch.Value;
        set => _launch.Value = value;
    }

    /// <summary>True from a takeover until the handback: the node's clock stops and only the human reports.</summary>
    public bool TakenOver { get; set; }

    /// <summary>What is left of the node's time limit; it stands still while the node is held or parked on a timer.</summary>
    public TimeSpan Left { get; set; }

    /// <summary>When the node's first session started: waits for a build slot count from here.</summary>
    public DateTimeOffset? Since { get; set; }

    /// <summary>What the time limit got back for those waits, and everything the step's jobs waited.</summary>
    public (TimeSpan Added, TimeSpan Waited) SlotWait { get; set; }

    /// <summary>What the time limit got back for the time Sindri was stopped (issue 6025).</summary>
    public TimeSpan DownAdded { get; set; }

    /// <summary>The report the workflow was given, or null.</summary>
    public AgentNodeDelivery? Report { get; set; }
}
