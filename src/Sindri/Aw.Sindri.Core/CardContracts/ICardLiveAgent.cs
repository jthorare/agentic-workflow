using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The agent that runs for a card, as the wake call reaches it (issue 6030; docs/teams/linux/seams.md section 1). It starts one only for a card that never had one (issue 6086), and continues an ended conversation.</summary>
public interface ICardLiveAgent
{
    /// <summary>
    /// Keeps the message in the card's queue and types it when the agent's turn has ended. An event key the card already has keeps nothing and
    /// answers with the first message. Refuses a card whose agent takes no line (SND-WAKE-001) and what the queue refuses.
    /// </summary>
    /// <param name="card">The card, read under its lock.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Cancels the reads; a message that is being typed is typed to its end.</param>
    /// <returns>What became of it.</returns>
    public ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken);

    /// <summary>What became of a message that was kept before. Nothing is sent.</summary>
    /// <param name="wake">The message.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The message with its launch.</returns>
    public ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken);

    /// <summary>Whether the card never had an agent and none starts, so a caller may start one on a card that is not its own.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True when it did not.</returns>
    public ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken);

    /// <summary>The number of the card's seat: how many agents Sindri has started for the card, 0 for none.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The number.</returns>
    public ValueTask<Result<long>> Number(BoardCardDetail card, CancellationToken cancellationToken);

    /// <summary>Whether a launch belongs to the card: the card links its session, or a run of the card started it.</summary>
    /// <param name="card">The card.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True when it is the card's.</returns>
    public ValueTask<Result<bool>> Has(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken);

    /// <summary>Whether the start a waiting message asked for failed or was never asked, so the same call may start the next one.</summary>
    /// <param name="wake">The message.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True when it reached nobody.</returns>
    public ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken);

    /// <summary>Whether a waiting message is in the first message of a launch that has not failed, so its agent gets it.</summary>
    /// <param name="wake">The message.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True when it is too late to take it back.</returns>
    public ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken);
}
