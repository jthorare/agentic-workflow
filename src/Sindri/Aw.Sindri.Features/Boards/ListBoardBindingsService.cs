using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Lists a board's column-to-workflow bindings and its auto-move setting (issue 5524). A query: it reads the views alone and takes no write port (ARCH-CQRS-002), so it never
/// reaches the ledger's writer through <see cref="BoardBindings"/>. It still waits for the views to reach the ledger head, read through <see cref="ILedgerReader"/>, so a
/// 'board_bindings' call right after a save sees that save.
/// </summary>
/// <param name="views">The boards and their bindings.</param>
/// <param name="ledger">The ledger's read-only port, for its head.</param>
/// <param name="progress">How far the views have caught up.</param>
/// <param name="callers">The caller; a read needs one.</param>
internal sealed class ListBoardBindingsService(IViewReader views, ILedgerReader ledger, IProjectorStatus progress, ICallerContextAccessor callers)
    : IService<ListBoardBindingsRequest, ListBoardBindingsResponse>
{
    public async ValueTask<Result<ListBoardBindingsResponse>> Handle(ListBoardBindingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("board bindings need a caller");
        }

        if (!BoardId.TryFrom(request.Board?.Trim() ?? string.Empty, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{request.Board}' is not a valid board id");
        }

        var ready = await ViewsReady.WaitAsQuery(progress, ledger, "board bindings weren't read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is not { } row)
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {boardId.Value}");
        }

        var listed = await views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, boardId.Value, cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error : new ListBoardBindingsResponse(row.Id, row.AutoMove, Ordered(listed.Value));
    }

    private static List<BoardBindingRow> Ordered(IReadOnlyList<BoardBindingRow> rows) =>
        [.. rows
            .OrderBy(static b => b.Column, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static b => b.Event, StringComparer.Ordinal)
            .ThenBy(static b => b.Workflow.Value, StringComparer.Ordinal)
            .ThenBy(static b => b.Id.Value, StringComparer.Ordinal)];
}
