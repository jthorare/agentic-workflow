using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Syncs a Linear project-backed board on demand (POST /sindri/boards/{board}/sync-linear, 'sindri board sync &lt;board&gt;', MCP board_sync_linear; issue 5524).
/// Both the owner and authenticated agent sessions may run it; every card write carries the caller's attribution.
/// </summary>
internal sealed class SyncBoardLinearService(IViewReader views, BoardLinearProjectSync sync, ICallerContextAccessor callers)
    : IService<SyncBoardLinearRequest, SyncBoardLinearResponse>
{
    public async ValueTask<Result<SyncBoardLinearResponse>> Handle(SyncBoardLinearRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("SyncBoardLinear needs a caller");
        }

        if (!BoardId.TryFrom(request.Board, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a board id");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return board.Value is not { Archived: false } || (board.Value.Assignee is not null && !BoardAssignee.MayRead(callers.Current))
            ? SindriErrors.BoardNotFound.With($"No board {request.Board} (sindri board list shows them)")
            : await sync.SyncBoard(board.Value, cancellationToken).ConfigureAwait(false);
    }
}
