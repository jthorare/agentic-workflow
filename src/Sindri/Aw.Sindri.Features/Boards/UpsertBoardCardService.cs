using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Adds a card or updates the one the same work has (issue 5247; desk, the owner's): names the work's source (a Linear issue by its immutable id, or a local id minted from the
/// request's key, else from this command's id, or the issue a typed title names) and hands it to <see cref="IBoardCards.Upsert"/>.
/// </summary>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="pasted">Reads a title typed into the add box as an issue.</param>
/// <param name="removed">Brings back the removed card the add box asked for.</param>
internal sealed class UpsertBoardCardService(IBoardCards cards, ICallerContextAccessor callers, PastedIssue? pasted = null, RemovedCardReturn? removed = null) : IService<UpsertBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(UpsertBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "UpsertBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (!BoardId.TryFrom(request.Board?.Trim() ?? string.Empty, out var board))
        {
            return SindriErrors.InvalidInput.With("that is not a board id (sindri board list shows them)");
        }

        var wanted = await Wanted(request, board, caller.Value, cancellationToken).ConfigureAwait(false);
        if (wanted.IsError)
        {
            return wanted.Error;
        }

        var written = await cards.Upsert(wanted.Value, cancellationToken).ConfigureAwait(false);
        return removed is not null && request.TitleMayNameIssue && written is { IsError: false, Value.Card.Removed: true }
            ? await removed.Bring(caller.Value, written.Value.Card.Id, request.Column, cancellationToken).ConfigureAwait(false)
            : BoardCardCalls.Answer(caller.Value, written);
    }

    // The card to write: the issue a typed title names (issue 5952), else the work the request names.
    private async ValueTask<Result<BoardCardUpsert>> Wanted(UpsertBoardCardRequest request, BoardId board, CallerContext caller, CancellationToken cancellationToken)
    {
        if (pasted is not null && request is { TitleMayNameIssue: true, LinearIssue: null, IssueKey: null, LocalKey: null, PrimaryPr: null, Title: { } typed })
        {
            var named = await pasted.Read(board, typed, cancellationToken).ConfigureAwait(false);
            if (named.IsError)
            {
                return named.Error;
            }

            if (named.Value is { } issue)
            {
                return new BoardCardUpsert(board, issue.Source, issue.Title, issue.IssueKey, request.Column, PrimaryPr: null);
            }
        }

        var source = Source(request, caller);
        return source.IsError
            ? source.Error
            : new BoardCardUpsert(board, source.Value, request.Title ?? string.Empty, request.IssueKey, request.Column, request.PrimaryPr);
    }

    private static Result<BoardCardSource> Source(UpsertBoardCardRequest request, CallerContext caller)
    {
        if (request.LinearIssue is null)
        {
            return request.LocalKey is { } key && string.IsNullOrWhiteSpace(key)
                ? SindriErrors.InvalidInput.With("a local key is not empty")
                : BoardCardIds.Local(request.LocalKey?.Trim() ?? caller.CommandId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (request.LocalKey is not null)
        {
            return SindriErrors.InvalidInput.With("a card stands for a Linear issue or for local work, not both");
        }

        if (!BoardCardRules.TryWorkspace(request.Workspace, out _))
        {
            return SindriErrors.InvalidInput.With($"a workspace is 1 to {BoardCardRules.MaxWorkspace} characters on one line");
        }

        return BoardCardIds.Linear(request.LinearIssue, request.Workspace) is { } linear
            ? linear
            : SindriErrors.InvalidInput.With("a Linear issue is named by its id (a uuid, or linear:issue/<uuid>), not by its key: a key like AW-12 changes when the issue moves teams");
    }
}
