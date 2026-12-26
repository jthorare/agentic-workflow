using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts or resumes the card's own agent for a waiting message that has none (issues 6782 and 6752): it was kept while a run had the seat, or the
/// agent it was queued for has ended. A column's line may start a card's first agent; any other message only resumes one. A refused start is tried
/// again after a pause, an asked one is not.
/// </summary>
internal sealed class CardColumnStarts(CardReplyTargets targets, CardAgentStarts starts, CardWakeTurns turns)
{
    internal async ValueTask<Result<Unit>> Start(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var waits = await Waits(card, wake, cancellationToken).ConfigureAwait(false);
        if (waits.IsError || !waits.Value)
        {
            return waits.IsError ? waits.Error : Unit.Value;
        }

        var told = await starts.Tell(card, Message(card, wake), cancellationToken).ConfigureAwait(false);

        // why: a column's line whose launch was asked for is not asked again, the column repeats its key. Any other message is looked at again after a
        // pause, so a launch that is refused later does not leave it waiting for ever; the ledger keeps a second look from asking twice
        turns.Asked(wake.Request, refused: told.IsError || !CardColumnLines.Is(wake));
        return told.IsError ? told.Error : Unit.Value;
    }

    // whether nothing runs that could take the message, and it is time to ask for an agent
    private async ValueTask<Result<bool>> Waits(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError || own.Value.RunOpen || own.Value.Launch is not null || !turns.MayAsk(wake.Request))
        {
            return own.IsError ? own.Error : false;
        }

        return await Due(wake, cancellationToken).ConfigureAwait(false);
    }

    private static NewCardWake Message(BoardCardDetail card, CardWake wake) =>
        new(card.Card.Id, wake.Request, wake.Hash, wake.Payload, wake.Source) { Actor = wake.Actor, MayStart = CardColumnLines.Is(wake) || CardWakeSentences.IsPerson(wake.Source) };

    // a line aimed at an agent is due once that agent ran and ended, or was refused; one aimed at none, when no start was ever asked for it
    private async ValueTask<Result<bool>> Due(CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is { } meant)
        {
            return await targets.Over(meant, cancellationToken).ConfigureAwait(false);
        }

        var requested = await starts.Requested(wake, cancellationToken).ConfigureAwait(false);
        return requested.IsError ? requested.Error : !requested.Value;
    }

    /// <inheritdoc cref="CardAgentResume.Coming"/>
    internal ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken) => starts.Coming(launch, cancellationToken);
}
