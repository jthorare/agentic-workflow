using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Adds several cards to a board in one call (issue 6102).</summary>
/// <param name="cards">The writer.</param>
/// <param name="callers">The caller.</param>
internal sealed class AddBoardCardsService(IBoardCardBatches cards, ICallerContextAccessor callers) : IService<AddBoardCardsRequest, AddBoardCardsResponse>
{
    public async ValueTask<Result<AddBoardCardsResponse>> Handle(AddBoardCardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "AddBoardCards");
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (!BoardId.TryFrom(request.Board?.Trim() ?? string.Empty, out var board))
        {
            return SindriErrors.InvalidInput.With("that is not a board id (sindri board list shows them)");
        }

        var written = await cards.AddMany(board, request, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : new AddBoardCardsResponse(new CommandAccepted(caller.Value.CommandId, written.Value.Sequence), written.Value.Cards);
    }
}
