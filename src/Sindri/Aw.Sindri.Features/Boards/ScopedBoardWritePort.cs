using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The engine's singleton <see cref="IBoardWritePort"/>: graph blocks are singletons while <see cref="WorkflowBoardWriter"/> is scoped, so the registration lambda opens an async scope
/// per call (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="createBoard">Creates one board inside a fresh scope.</param>
/// <param name="upsertCard">Upserts one card inside a fresh scope.</param>
/// <param name="linkCard">Links one card inside a fresh scope.</param>
/// <param name="moveCard">Moves one card inside a fresh scope.</param>
internal sealed class ScopedBoardWritePort(
    Func<BoardToCreate, CancellationToken, ValueTask<Result<BoardMade>>> createBoard,
    Func<BoardCardToUpsert, CancellationToken, ValueTask<Result<BoardCardMade>>> upsertCard,
    Func<BoardCardToLink, CancellationToken, ValueTask<Result<BoardCardLinkedResult>>> linkCard,
    Func<BoardCardToMove, CancellationToken, ValueTask<Result<BoardCardMovedResult>>> moveCard) : IBoardWritePort
{
    public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) => createBoard(board, cancellationToken);

    public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) => upsertCard(card, cancellationToken);

    public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken) => linkCard(link, cancellationToken);

    public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken) => moveCard(move, cancellationToken);
}
