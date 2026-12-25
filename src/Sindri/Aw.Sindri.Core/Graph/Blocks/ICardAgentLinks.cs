using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Puts the agent of a workflow step on the card the run is for (issue 6294): its session, and the branch it works on.</summary>
public interface ICardAgentLinks
{
    /// <summary>Links the session and the branch. A run with no card, a test run and a card that refuses write nothing; nothing here fails the step.</summary>
    /// <param name="run">The run.</param>
    /// <param name="launch">The step's launch, whose session is up.</param>
    /// <param name="agent">The agent it runs.</param>
    /// <param name="checkout">The checkout the step's worktree was made in.</param>
    /// <param name="branch">The branch the worktree is on.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    public ValueTask Link(WorkflowRun run, LaunchId launch, AgentId agent, string checkout, string branch, CancellationToken cancellationToken);
}
