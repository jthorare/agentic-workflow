using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Adds a card or updates the one the same work has (issue 5247; desk, the owner's): names the work's source (a Linear issue by its immutable id, or a local id minted from the
/// request's key, else from this command's id) and hands it to <see cref="IBoardCards.Upsert"/>. A title typed into the add box that only names an issue goes to <see cref="PastedIssueCard"/>.
/// </summary>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="pasted">Puts the issue a typed title names on the board.</param>
[AwUngatedCommand]
internal sealed class UpsertBoardCardService(IBoardCards cards, ICallerContextAccessor callers, PastedIssueCard? pasted = null) : IService<UpsertBoardCardRequest, BoardCardResponse>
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

        return await Write(request, board, caller.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardResponse>> Write(UpsertBoardCardRequest request, BoardId board, CallerContext caller, CancellationToken cancellationToken)
    {
        if (pasted is not null && NamesIssue(request))
        {
            // why: a person who types a removed card's key wants it back; an agent that sends its list again must not undo a removal (issue 6102)
            var put = await pasted.Put(board, request.Title, request.Column, keepRemoved: caller.Class == CallerClass.Session, cancellationToken).ConfigureAwait(false);
            if (put.IsError)
            {
                return put.Error;
            }

            if (put.Value is { } written)
            {
                return BoardCardCalls.Answer(caller, written);
            }
        }

        if (await SecondCard(request, board, cancellationToken).ConfigureAwait(false) is { } second)
        {
            return second;
        }

        var source = Source(request, caller);
        return source.IsError
            ? source.Error
            : BoardCardCalls.Answer(caller, await cards.Upsert(new BoardCardUpsert(board, source.Value, request.Title ?? string.Empty, request.IssueKey, request.Column, request.PrimaryPr), cancellationToken).ConfigureAwait(false));
    }

    private static bool NamesIssue(UpsertBoardCardRequest request) =>
        request is { TitleMayNameIssue: true, Title: not null, LinearIssue: null, IssueKey: null, LocalKey: null, PrimaryPr: null };

    // a key title beside a PR or a key of its own would make a second, plain card next to the issue's card
    private async ValueTask<Error?> SecondCard(UpsertBoardCardRequest request, BoardId board, CancellationToken cancellationToken)
    {
        if (pasted is null || request is not { TitleMayNameIssue: true, Title: not null, LinearIssue: null } || (request.PrimaryPr ?? request.LocalKey ?? request.IssueKey) is null)
        {
            return null;
        }

        var names = await pasted.Names(board, request.Title, cancellationToken).ConfigureAwait(false);
        if (names.IsError)
        {
            return names.Error;
        }

        return names.Value
            ? SindriErrors.InvalidInput.With("a title that is only an issue key or link takes no pr, localKey or issueKey: send it alone and link the PR with board_card_link, or send source 'local' for a plain card")
            : null;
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
