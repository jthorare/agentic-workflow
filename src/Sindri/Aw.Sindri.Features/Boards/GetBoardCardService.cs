using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>One card with its links and history (issue 5247), from the views: SND-CARD-404 when no card has that id. An agent session may read it.</summary>
/// <param name="cards">The cards.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="replies">The reply history and destination.</param>
/// <param name="boards">Reads the card's board, so the card's status is the one the board shows.</param>
/// <param name="seats">Reads who sits at the card.</param>
/// <param name="logger">Says when the seat could not be read.</param>
internal sealed partial class GetBoardCardService(IBoardCards cards, IProjectorStatus status, ICallerContextAccessor callers, CardReplyReader replies, BoardReading boards, ICardSeats seats, ILogger<GetBoardCardService> logger) : IService<GetBoardCardRequest, GetBoardCardResponse>
{
    public async ValueTask<Result<GetBoardCardResponse>> Handle(GetBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("a card needs a caller");
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var read = await cards.Get(card.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } detail)
        {
            return SindriErrors.CardNotFound.With($"No card {card.Value.Value} (sindri board show <board> --json lists a board's cards)");
        }

        var shown = await Status(detail.Card, caller, cancellationToken).ConfigureAwait(false);
        var reply = await replies.Read(detail, request.BeforeSeq, request.Limit, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        var seat = await Seat(detail, cancellationToken).ConfigureAwait(false);
        return new GetBoardCardResponse(status.Current.AsOf, detail.Card, detail.Links, detail.History)
        {
            Status = shown,
            Replies = reply.Value.Page.Rows,
            NextBeforeSeq = reply.Value.Page.Next,
            Reply = CardWakeSentences.WithReasons(reply.Value.State, seat),
            Agent = seat,
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The seat of a card could not be read: {Code}")]
    private static partial void LogSeat(ILogger logger, string code);

    // why: the seat is an extra too; a card whose seat can't be read still reads
    private async ValueTask<CardAgentSeat?> Seat(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var seat = await seats.Read(card, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            LogSeat(logger, seat.Error.Code);
            return null;
        }

        return seat.Value;
    }

    // why: the status is an extra; a board that can't be read must not take the card and its reply box away, and says no status rather than a wrong one
    private async ValueTask<CardStatus?> Status(BoardCardRow card, CallerContext caller, CancellationToken cancellationToken)
    {
        var board = await boards.Read(card.Board, card.Id, caller, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return null;
        }

        var composed = board.Value;
        return composed?.Cards.FirstOrDefault(c => c.Card.Id == card.Id)?.Status ?? CardStatuses.Of(card, composed?.Board.Columns ?? []);
    }
}
