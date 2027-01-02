using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// One board's numbers for a period, counted from the ledger's first event on, so they look back to the first card: SND-BOARD-404 when no board has that id.
/// An agent session may read them.
/// </summary>
/// <param name="views">The boards, for the name and the columns.</param>
/// <param name="ledger">The events, read in pages.</param>
/// <param name="events">Reads payloads.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="clock">The end of the period.</param>
[AwQuery]
internal sealed class GetBoardNumbersService(IBoardViewReader views, ILedgerReader ledger, EventFactory events,
    ICallerContextAccessor callers, TimeProvider clock) : IService<GetBoardNumbersRequest, GetBoardNumbersResponse>
{
    private const int Page = 2_000;

    private static readonly LedgerFilter _filter = new(TypeFilter.Parse(BoardNumbersFold.Types).Value, Item: null, ScanLimit: 50_000);

    public async ValueTask<Result<GetBoardNumbersResponse>> Handle(GetBoardNumbersRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a board's numbers need a caller");
        }

        var board = await Board(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var now = clock.GetUtcNow();
        if (SinceText.Parse(request.Since, now) is not { } since)
        {
            return SindriErrors.InvalidInput.With("since is '7d', a date (2026-01-31) or an RFC 3339 time");
        }

        var fold = new BoardNumbersFold(board.Value, BoardDoneColumn.Of(board.Value.Columns), since, now, events);
        if (await Fill(fold, cancellationToken).ConfigureAwait(false) is { } unread)
        {
            return unread;
        }

        return new GetBoardNumbersResponse(request.Public ? null : board.Value.Name, since, now, fold.Numbers(named: !request.Public));
    }

    private async ValueTask<Result<BoardRow>> Board(string text, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(text, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{text}' is not a board id");
        }

        var rows = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        return rows.Value.FirstOrDefault(b => b.Id == id) is { } board
            ? board
            : SindriErrors.BoardNotFound.With($"No board {text} (sindri board list shows them)");
    }

    // every event up to the head as it stood at the start, a page at a time
    private async ValueTask<Error?> Fill(BoardNumbersFold fold, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        for (var cursor = 0L; cursor < head.Value;)
        {
            var scan = await ledger.Scan(cursor, Page, _filter, cancellationToken).ConfigureAwait(false);
            if (scan.IsError)
            {
                return scan.Error;
            }

            foreach (var recorded in scan.Value.Events)
            {
                if (fold.Apply(recorded) is { } unread)
                {
                    return unread;
                }
            }

            if (scan.Value.ScannedTo <= cursor)
            {
                break;
            }

            cursor = scan.Value.ScannedTo;
        }

        return null;
    }
}
