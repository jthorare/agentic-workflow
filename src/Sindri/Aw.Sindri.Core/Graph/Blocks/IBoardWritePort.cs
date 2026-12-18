using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where 'board_create' and 'board_card_upsert' workflow nodes write boards and cards through the same handlers as HTTP/CLI/MCP.</summary>
public interface IBoardWritePort
{
    /// <summary>Creates a board.</summary>
    /// <param name="board">The board to create.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created board, or why it was refused.</returns>
    public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken);

    /// <summary>Adds or updates a board card.</summary>
    /// <param name="card">The card to upsert.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The upserted card, or why it was refused.</returns>
    public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken);
}
