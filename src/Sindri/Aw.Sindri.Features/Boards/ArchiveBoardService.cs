using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Archives or restores a board (desk, full human/agent parity): records 'board.archived' on the ledger so the board row stays in views.db with Archived = true.
/// Keeping the archived row ensures <see cref="DefaultBoards"/> does not recreate an archived default 'repo:*' board, frees the name for reuse, and keeps history intact.
/// </summary>
[AwCommand]
internal sealed class ArchiveBoardService(
    IBoardViewReader views,
    IProjectorStatus progress,
    IBoardLedger ledger,
    HeldLease held,
    EventFactory events,
    ICallerContextAccessor callers,
    TimeProvider clock)
    : IService<ArchiveBoardRequest, ArchiveBoardResponse>
{
    public async ValueTask<Result<ArchiveBoardResponse>> Handle(ArchiveBoardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "ArchiveBoard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var loaded = await LoadBoard(request.Board, cancellationToken).ConfigureAwait(false);
        return loaded.IsError
            ? loaded.Error
            : await RecordArchive(loaded.Value, request.Archived, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardRow>> LoadBoard(string? boardText, CancellationToken cancellationToken)
    {
        if (!BoardId.TryFrom(boardText?.Trim() ?? string.Empty, out var boardId))
        {
            return SindriErrors.InvalidInput.With($"'{boardText}' is not a valid board id");
        }

        var ready = await ViewsReady.Wait(progress, ledger, "board wasn't read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var read = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : read.Value ?? (Result<BoardRow>)SindriErrors.BoardNotFound.With($"No board {boardId.Value} (sindri board list shows them)");
    }

    private async ValueTask<Result<ArchiveBoardResponse>> RecordArchive(BoardRow board, bool archived, CancellationToken cancellationToken)
    {
        if (board.Archived == archived)
        {
            return new ArchiveBoardResponse(board, Sequence: 0);
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"board.archived:{board.Id.Value}:{archived}:{clock.GetUtcNow().UtcTicks}");
        var appended = await ledger.Append(events.Entry(EventTypes.BoardArchived, new BoardArchived(board.Id, archived), key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new ArchiveBoardResponse(board with { Archived = archived }, appended.Value.Sequence);
    }
}
