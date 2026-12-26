using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>A column's waiting line belongs to one stay of its card in one column (issue 6782): it is dropped when that stay is over or the card is hands-off.</summary>
internal sealed class CardColumnLines(ICardAutomationGate gate, ICardColumnEntry entries, ICardWakes wakes, IBoardCards cards)
{
    /// <summary>The source of a column's message in the card's queue.</summary>
    internal const string Source = "column";

    internal static bool Is(CardWake wake) => string.Equals(wake.Source, Source, StringComparison.Ordinal);

    /// <summary>What a column's message keeps of the card's stay.</summary>
    internal async ValueTask<Result<string>> Stamp(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var entry = await entries.Current(card, cancellationToken).ConfigureAwait(false);
        return entry.IsError ? entry.Error : string.Create(CultureInfo.InvariantCulture, $"column:{entry.Value.Entry}:{entry.Value.Column}");
    }

    /// <summary>Takes a waiting line back when the card moved on; true when it did.</summary>
    internal async ValueTask<Result<bool>> Dropped(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var stamp = await Stamp(card, cancellationToken).ConfigureAwait(false);
        if (stamp.IsError)
        {
            return stamp.Error;
        }

        return !card.Card.HandsOff && !card.Card.Archived && string.Equals(stamp.Value, wake.Hash, StringComparison.Ordinal)
            ? false
            : await Drop(wake, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="type"/> under the card's lock, with the card as it is now, unless the line is dropped first. True when it typed.</summary>
    internal async ValueTask<Result<bool>> Locked(CardWake wake, Func<BoardCardDetail, ValueTask<Result<bool>>> type, CancellationToken cancellationToken)
    {
        var typed = await gate.Automated(wake.Card, async (_, ct) =>
        {
            var read = await cards.Get(wake.Card, ct).ConfigureAwait(false);
            return read.IsError || read.Value is not { } now ? (read.IsError ? read.Error : Results.Success(value: false)) : await type(now).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        // why: the gate refuses a hands-off or removed card before it looks, and that drops the line
        if (typed.IsError && string.Equals(typed.Error.Code, Core.SindriErrors.CardHandsOff.Code, StringComparison.Ordinal))
        {
            var dropped = await Drop(wake, cancellationToken).ConfigureAwait(false);
            return dropped.IsError ? dropped.Error : false;
        }

        return typed;
    }

    private async ValueTask<Result<bool>> Drop(CardWake wake, CancellationToken cancellationToken)
    {
        var cancelled = await wakes.Cancel(wake.Request, cancellationToken).ConfigureAwait(false);
        return cancelled.IsError ? cancelled.Error : true;
    }
}
