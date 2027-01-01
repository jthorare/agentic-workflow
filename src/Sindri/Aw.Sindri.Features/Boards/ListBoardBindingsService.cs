using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists a board's column-to-workflow bindings and its auto-move setting (issue 5524).</summary>
/// <param name="views">The views, read as they stand (a query takes no ledger port; read-your-writes holds the response until the views catch up).</param>
/// <param name="callers">The caller; a read needs one.</param>
[AwQuery]
internal sealed class ListBoardBindingsService(IBoardViewReader views, ICallerContextAccessor callers)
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

        var board = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is not { Archived: false } row)
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {boardId.Value}");
        }

        var listed = await views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ordered = Ordered(listed.Value);
        return new ListBoardBindingsResponse(
            row.Id, row.AutoMove, [.. ordered.Where(static b => b.Skills is null)], BoardBindingCircles.Sentences(listed.Value), [.. ordered.Where(static b => b.Skills is not null)]);
    }

    private static List<BoardBindingRow> Ordered(IReadOnlyList<BoardBindingRow> rows) =>
        [.. rows
            .OrderBy(static b => b.Column, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static b => b.Event, StringComparer.Ordinal)
            .ThenBy(static b => b.Workflow?.Value, StringComparer.Ordinal)
            .ThenBy(static b => b.Id.Value, StringComparer.Ordinal)];
}
