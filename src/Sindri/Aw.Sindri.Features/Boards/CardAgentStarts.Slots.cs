using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class CardAgentStarts
{
    private const string NoSlot = "Queued: as many agents run as the limit allows. This one starts when a slot is free.";

    /// <summary>A column's line for a card where no agent runs: the agent starts when a slot is free, else the line waits in the card's queue and the delivery pass asks again.</summary>
    internal async ValueTask<Result<CardAgentTold>> TellInTurn(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var free = await Slot(card, since: null, cancellationToken).ConfigureAwait(false);
        if (free.IsError)
        {
            return free.Error;
        }

        if (free.Value)
        {
            return await TellWithSlot(card, message, cancellationToken).ConfigureAwait(false);
        }

        var kept = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, Launch: null, Run: null, Node: null, NoSlot) { Held = true };
    }

    // whether the agent may start now, true without a limit; 'since' is when the waiting line was kept, null for one that comes now
    private async ValueTask<Result<bool>> Slot(BoardCardDetail card, DateTimeOffset? since, CancellationToken cancellationToken) =>
        places?.Slots is not { } slots ? true : await slots.Enter(card.Card, since, cancellationToken).ConfigureAwait(false);

    /// <summary>Asks for an agent for a waiting message; null while a column's line waits for a slot.</summary>
    internal async ValueTask<Result<CardAgentTold?>> TellWaiting(BoardCardDetail card, CardWake wake, NewCardWake message, CancellationToken cancellationToken)
    {
        if (!CardColumnLines.Is(wake))
        {
            return (await Tell(card, message, cancellationToken).ConfigureAwait(false)).Map(static t => (CardAgentTold?)t);
        }

        var free = await Slot(card, wake.At, cancellationToken).ConfigureAwait(false);
        if (free.IsError || !free.Value)
        {
            return free.IsError ? free.Error : Results.Success<CardAgentTold?>(value: null);
        }

        return (await TellWithSlot(card, message, cancellationToken).ConfigureAwait(false)).Map(static t => (CardAgentTold?)t);
    }

    /// <inheritdoc cref="CardFirstLook.Late"/>
    internal async ValueTask<Result<ItemOpenRequested?>> Late(CardWake wake, int most, CancellationToken cancellationToken) =>
        first is null ? Results.Success<ItemOpenRequested?>(value: null) : await first.Late(wake, most, cancellationToken).ConfigureAwait(false);

    // a start that came to nothing gives its slot back
    private async ValueTask<Result<CardAgentTold>> TellWithSlot(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var told = await Tell(card, message, cancellationToken).ConfigureAwait(false);
        if (told.IsError || told.Value.Held || told.Value.Launch is null)
        {
            places?.Slots?.Back(card.Card.Id);
        }

        return told;
    }
}
