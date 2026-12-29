using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where the 'board_create' and 'board_card_*' workflow nodes write boards and cards through the same handlers as HTTP/CLI/MCP.</summary>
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

    /// <summary>Links a PR, evidence path, run, session, or branch onto a board card.</summary>
    /// <param name="link">The link to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The updated card summary, or why it was refused.</returns>
    public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken);

    /// <summary>Moves a card to another column of its board and starts what leaving and entering the columns starts.</summary>
    /// <param name="move">The card and the column.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Where the card is now; a card already in the column writes and starts nothing. SND-BOARD-003 for a hands-off, removed or archived card, SND-CLI-003 for a column the board doesn't have, SND-CARD-404 for an unknown card.</returns>
    public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken);
}
