using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// <see cref="IBoardWritePort"/> over <see cref="CreateBoardService"/> and <see cref="UpsertBoardCardService"/>, running as 'service:workflow'.
/// Scoped like the handlers: <see cref="ScopedBoardWritePort"/> is the engine's singleton port and opens a scope per call.
/// </summary>
/// <param name="createBoard">Creates a board.</param>
/// <param name="upsertCard">Upserts a board card.</param>
/// <param name="callers">Enters 'service:workflow' for each write.</param>
internal sealed class WorkflowBoardWriter(CreateBoardService createBoard, UpsertBoardCardService upsertCard, ICallerContextAccessor callers) : IBoardWritePort
{
    public async ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        using var entered = callers.EnterService("workflow");
        var created = await createBoard.Handle(new CreateBoardRequest(board.Name, board.Repo), cancellationToken).ConfigureAwait(false);
        return created.IsError ? created.Error : new BoardMade(created.Value.Board.Id, created.Value.Board.Name, created.Value.Board.Repo);
    }

    public async ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        using var entered = callers.EnterService("workflow");
        var upserted = await upsertCard.Handle(
            new UpsertBoardCardRequest(card.Board.Value, card.Title, card.LinearIssue, card.IssueKey, card.Workspace, card.LocalKey, card.Column),
            cancellationToken).ConfigureAwait(false);
        return upserted.IsError ? upserted.Error : new BoardCardMade(upserted.Value.Card.Id, upserted.Value.Card.Board, upserted.Value.Card.Column, upserted.Value.Card.Version, upserted.Value.Changed);
    }
}
