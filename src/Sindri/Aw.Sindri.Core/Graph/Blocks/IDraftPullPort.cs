using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Where an 'open_draft_pr' node pushes a step's branch and opens a draft pull request for a card (issue 6266). The port never pushes to a branch a caller names, never forces,
/// never marks a pull request ready and never merges one.
/// </summary>
public interface IDraftPullPort
{
    /// <summary>Pushes the branch of the node and opens the card's draft pull request, or finds the one an earlier call opened. A retry opens no second pull request.</summary>
    /// <param name="ask">The run, the node, the card and the texts.</param>
    /// <param name="cancellationToken">Cancels the reads, the push and the forge calls.</param>
    /// <returns>The pull request; an error when the push is not allowed, the secret scan found something or could not run, the remote branch holds other work, or the forge refused.</returns>
    public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken);
}
