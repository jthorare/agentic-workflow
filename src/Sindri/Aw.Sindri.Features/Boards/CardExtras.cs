using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's read adds when it can be read: who sits at the card, and what its column tells the agent. A failure leaves it out.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardExtras(ICardSeats seats, ICardColumnBrief briefs, ILogger<CardExtras> logger)
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "The seat of a card could not be read: {Code}")]
    private static partial void LogSeat(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The brief of a card's column could not be read: {Code}")]
    private static partial void LogBrief(ILogger logger, string code);

    // why: an extra, like the seat; card reads only expose guidance and workflows, so skip memory recall
    internal async ValueTask<CardColumnBrief?> Brief(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var brief = await briefs.Current(card, includeMemories: false, cancellationToken).ConfigureAwait(false);
        if (brief.IsError)
        {
            LogBrief(logger, brief.Error.Code);
            return null;
        }

        return brief.Value;
    }

    // why: the seat is an extra too; a card whose seat can't be read still reads
    internal async ValueTask<CardAgentSeat?> Seat(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var seat = await seats.Read(card, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            LogSeat(logger, seat.Error.Code);
            return null;
        }

        return seat.Value;
    }
}
