using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>The boards' names and the cards of the board that showed last.</summary>
/// <param name="At">When it was read.</param>
/// <param name="Boards">The boards.</param>
/// <param name="Board">The board that showed.</param>
#pragma warning disable MA0182 // why: only the tests use it until the tabs do, in the next commit
internal sealed record BoardsSnapshot(DateTimeOffset At, IReadOnlyList<BoardRowView> Boards, ComposedBoardView Board) : ISnapshot
#pragma warning restore MA0182
{
    /// <summary>Takes what the phone draws of a read. The notes of a card stay off the disk: they are long, and a person reads them after the fresh read.</summary>
    /// <param name="at">When it was read.</param>
    /// <param name="boards">The boards.</param>
    /// <param name="board">The board that shows.</param>
    /// <returns>The snapshot.</returns>
    internal static BoardsSnapshot Of(DateTimeOffset at, IReadOnlyList<BoardRowView> boards, ComposedBoardView board) => new(at, boards, board with
    {
        Cards = board.Cards is { } cards ? [.. cards.Select(static c => c with { Card = c.Card with { Notes = null } })] : null,
        Saved = null,
        Removed = null,
        Finished = null,
    });
}
