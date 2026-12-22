using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>One card with its links and history (issue 5247), from the views: SND-CARD-404 when no card has that id. An agent session may read it.</summary>
/// <param name="cards">The cards.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="views">The boards.</param>
internal sealed class GetBoardCardService(IBoardCards cards, IProjectorStatus status, ICallerContextAccessor callers, IViewReader views) : IService<GetBoardCardRequest, GetBoardCardResponse>
{
    public async ValueTask<Result<GetBoardCardResponse>> Handle(GetBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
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

        if (read.Value is { } found && !BoardAssignee.MayRead(callers.Current))
        {
            var board = await views.Get<BoardRow>(ViewNames.Boards, found.Card.Board.Value, cancellationToken).ConfigureAwait(false);
            if (board.IsError || board.Value?.Assignee is not null)
            {
                return board.IsError ? board.Error : SindriErrors.CardNotFound.With($"No card {card.Value.Value} (sindri board show <board> --json lists a board's cards)");
            }
        }

        return read.Value is { } detail
            ? new GetBoardCardResponse(status.Current.AsOf, detail.Card, detail.Links, detail.History)
            : SindriErrors.CardNotFound.With($"No card {card.Value.Value} (sindri board show <board> --json lists a board's cards)");
    }
}
