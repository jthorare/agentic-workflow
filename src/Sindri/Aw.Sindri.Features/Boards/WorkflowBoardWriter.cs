using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// <see cref="IBoardWritePort"/> over <see cref="WorkflowBoardCreator"/>, <see cref="WorkflowBoardCardUpserter"/>, <see cref="WorkflowBoardCardLinker"/> and <see cref="WorkflowBoardCardMover"/>, running as 'service:workflow'.
/// Scoped like the handlers: <see cref="ScopedBoardWritePort"/> is the engine's singleton port and opens a scope per call.
/// </summary>
/// <param name="creator">Creates boards.</param>
/// <param name="upserter">Upserts board cards.</param>
/// <param name="linker">Links PRs, evidence, runs, sessions, and branches onto board cards.</param>
/// <param name="mover">Moves board cards.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardWriter(WorkflowBoardCreator creator, WorkflowBoardCardUpserter upserter, WorkflowBoardCardLinker linker, WorkflowBoardCardMover mover) : IBoardWritePort
{
    public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) =>
        creator.Create(board, cancellationToken);

    public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) =>
        upserter.Upsert(card, cancellationToken);

    public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken) =>
        linker.Link(link, cancellationToken);

    public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken) =>
        mover.Move(move, cancellationToken);
}
