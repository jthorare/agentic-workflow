using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The owner's opt-in of a manual board to the assigned-to-me source, then its first sync. Cards and links stay; until that sync completes the board shows what it showed.
/// Refused for a project board and for Triage, which receives intake. Asking again just syncs.
/// </summary>
internal sealed class SetBoardAssigneeService(IViewReader views, BoardLinearProjectSync sync, BoardWriter writer, ICallerContextAccessor callers)
    : IService<SetBoardAssigneeRequest, SyncBoardLinearResponse>
{
    public async ValueTask<Result<SyncBoardLinearResponse>> Handle(SetBoardAssigneeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!BoardAssignee.MayRead(callers.Current))
        {
            return SindriErrors.AuthRefused.With("only the owner connects a board to their Linear assignments (run it in your own terminal or the app)");
        }

        if (!BoardId.TryFrom(request.Board, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a board id");
        }

        var found = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { Archived: false } board)
        {
            return SindriErrors.BoardNotFound.With($"No board {request.Board} (sindri board list shows them)");
        }

        if (board.Assignee is not null)
        {
            return await sync.SyncBoard(board, cancellationToken).ConfigureAwait(false);
        }

        if (board.ProjectKey is not null || string.Equals(board.Name, TriageBoardIntake.BoardName, StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.InvalidInput.With("only a manual board other than Triage can follow your assignments");
        }

        var assignee = await sync.Connected(cancellationToken).ConfigureAwait(false);
        if (assignee.IsError)
        {
            return assignee.Error;
        }

        var set = await writer.Record(new BoardAssigneeSet(id, assignee.Value), cancellationToken).ConfigureAwait(false);
        return set.IsError ? set.Error : await sync.SyncBoard(board with { Assignee = assignee.Value }, cancellationToken).ConfigureAwait(false);
    }
}
