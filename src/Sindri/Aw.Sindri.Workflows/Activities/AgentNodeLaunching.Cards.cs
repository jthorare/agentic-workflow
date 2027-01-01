using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The card links of <see cref="AgentNodeLaunching"/> (issue 6294).</summary>
internal sealed partial class AgentNodeLaunching
{
    /// <summary>Links a started agent on its run's card. Call it with no card lock held: each link takes it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="start">The agent, or null when no session started.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>Completes when the card has the links or refused them.</returns>
    public ValueTask PutOnCard(WorkflowRun run, CardAgentStart? start, CancellationToken cancellationToken) =>
        cards is null || start is null ? ValueTask.CompletedTask : cards.Link(run, start, cancellationToken);

    // only what the step really has: a session that is up, in a worktree on a branch
    private static CardAgentStart? OnCard(AgentLaunched launched, LaunchRequest request, Placed placed, AgentNodeRef node, WorkflowRun run)
    {
        if (launched is not { Failure: null, Waiting: false, Worktree: not null })
        {
            return null;
        }

        var branch = ContinuedStep.Of(run.Trigger, node.Node, node.ItemIndex)?.Origin.WorkBranch ?? NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex).WorkBranch;
        return new CardAgentStart(request.Launch, request.Agent, placed.Target.RepoPath, branch);
    }
}
