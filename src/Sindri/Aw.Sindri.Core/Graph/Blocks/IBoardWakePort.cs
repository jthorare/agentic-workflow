using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Where a 'board_card_wake' node decides who works on a red pull request (issue 5979): its card's running agent is told, a card with no agent gets one from the workflow, and nobody is woken
/// for a pull request without a card, for a hands-off card, or while an agent already works on its checks.
/// </summary>
public interface IBoardWakePort
{
    /// <summary>Decides, and tells the card's agent when it runs. A retry of the same run never tells it twice.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="cancellationToken">Cancels the wait for the card and the reads.</param>
    /// <returns>The branch to take; an error when a record could not be read, or when the card's agent runs but takes no message.</returns>
    public ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken);
}
