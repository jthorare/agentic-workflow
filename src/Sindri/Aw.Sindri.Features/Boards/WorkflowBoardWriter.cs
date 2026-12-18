using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// <see cref="IBoardWritePort"/> over <see cref="WorkflowBoardCreator"/> and <see cref="WorkflowBoardCardUpserter"/>, running as 'service:workflow'.
/// Scoped like the handlers: <see cref="ScopedBoardWritePort"/> is the engine's singleton port and opens a scope per call.
/// </summary>
/// <param name="creator">Creates boards.</param>
/// <param name="upserter">Upserts board cards.</param>
internal sealed class WorkflowBoardWriter(WorkflowBoardCreator creator, WorkflowBoardCardUpserter upserter) : IBoardWritePort
{
    public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) =>
        creator.Create(board, cancellationToken);

    public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) =>
        upserter.Upsert(card, cancellationToken);
}
