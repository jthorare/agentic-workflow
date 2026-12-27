using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// Which graph run launched a session. The loop guard of 'workflow_run' asks it, so an agent a workflow started can't start that workflow again; a run the session starts
/// or re-runs takes that run's board card (<see cref="CardBoundRun.Inherit"/>).
/// </summary>
public interface IGraphLaunchRuns
{
    /// <summary>The run that launched <paramref name="launch"/>.</summary>
    /// <param name="launch">The session's launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The run, or null when no graph run launched it (a person did, or a recipe); SND-LAUNCH-404 while nothing says how the launch started.</returns>
    public ValueTask<Result<WorkflowRunId?>> RunOf(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>The board card whose own agent a launch is: its first agent, or a resume of its agent by a wake.</summary>
    /// <param name="launch">The session's launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The card, or null for the launch of no card.</returns>
    public ValueTask<Result<BoardCardId?>> CardOf(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>The card of <see cref="CardOf"/> when Sindri itself knows it from the launch (<see cref="Events.ItemOpenRequested.CardKnown"/>): only that card's files follow a run the agent starts.</summary>
    /// <param name="launch">The session's launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The card, or null.</returns>
    public ValueTask<Result<BoardCardId?>> StampedCardOf(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<BoardCardId?>(value: null));

    /// <summary>The agent conversation a launch runs: a launch that resumes a conversation answers the same text as the launch that began it.</summary>
    /// <param name="launch">The session's launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The conversation, or null while nothing says which one it is.</returns>
    public ValueTask<Result<string?>> ConversationOf(LaunchId launch, CancellationToken cancellationToken);
}
