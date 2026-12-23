using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Where a 'board_settle' node settles a card whose PR merged (boards spec REQ-9, REQ-10): the card's worktrees are removed, never forced, then the card moves to its board's last column.
/// The live port decides by what Sindri recorded, never by what the node's config says: the run, the activation of its revision and the stored PR record.
/// </summary>
public interface IBoardSettlePort
{
    /// <summary>Settles a card. Settling a settled card changes nothing, so a retry after a crash finishes the job.</summary>
    /// <param name="run">The run the node belongs to.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the wait for the card and the work.</param>
    /// <returns>
    /// What was done; SND-AUTH-002 when the run may not settle this card, SND-BOARD-003 for a hands-off card, SND-CARD-404 for an unknown card, SND-GRAPH-102 when neither a stored record nor the run's merge event says
    /// the PR merged. After an error the card has not moved. A worktree with changes, unpushed commits, an agent in it or a lock is no error: it stays and <see cref="BoardSettled.Kept"/> names it.
    /// </returns>
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken);

    /// <summary>Settles the stored card whose primary PR matches <paramref name="pr"/> ('owner/repo#42', case-insensitive); returns null when no stored card holds that PR.</summary>
    /// <param name="run">The run the node belongs to.</param>
    /// <param name="pr">The pull request reference ('owner/repo#42').</param>
    /// <param name="cancellationToken">Cancels the wait for the card and the work.</param>
    /// <returns>What was done, or null when no stored card holds <paramref name="pr"/>.</returns>
    public ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken);
}
