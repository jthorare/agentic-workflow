using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Handoff;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Which node run an agent-node activity works on (PR 7).</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node.</param>
/// <param name="ItemIndex">The item's position inside a 'for_each', 0 for a node that runs once.</param>
/// <param name="Pivot">True for a continuation on another agent.</param>
/// <param name="From">With <paramref name="Pivot"/>, the agent that just stopped.</param>
/// <param name="After">With <paramref name="Pivot"/>, the launch being continued (it can be a timer follow-up): stopped before the continuation starts.</param>
internal sealed record AgentNodeRef(WorkflowRunId Run, NodeId Node, int ItemIndex, bool Pivot = false, string? From = null, string? After = null)
{
    public int TurnIndex { get; init; }
    public ColdSwitchBrief? Brief { get; init; }

    /// <summary>For a continuation, the agent a person picked for this session; null takes the other agent.</summary>
    public string? To { get; init; }

    /// <summary>With <see cref="To"/>, the picked model; null for the agent's default.</summary>
    public string? ToModel { get; init; }

    public int PivotNumber => Math.Max(1, TurnIndex);

    // The five lines a session needs to pick the work up cold. The work itself is in the worktree both sessions use, so the lines point there instead of copying it.
    internal ColdSwitchBrief Handoff() => new(
        $"Finish the task of node '{Node.Value}' below. Another agent started it.",
        "The previous agent stopped mid-task (usage limit or a switch after a stall or request). Its commits and uncommitted edits are in this worktree.",
        "Run 'git status' and 'git diff' here first. Check which pushes, PRs and comments already exist.",
        "Continue from what is there. Do not redo, revert or discard it.",
        "none");
}
