using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Where a 'board_card_wake' node decides who works on a red pull request (issue 5979): its card's own agent gets the message, a card with no agent to go on gets one from the workflow, and nobody is woken
/// for a pull request without a card, for a hands-off card, or while an agent already works on its checks.
/// </summary>
public interface IBoardWakePort
{
    /// <summary>Decides, and gives the card's agent the message. One commit is one message.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="cancellationToken">Cancels the wait for the card and the reads.</param>
    /// <returns>The branch to take; an error when a record could not be read, or when the card's agent refuses the message.</returns>
    public ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken);
}
