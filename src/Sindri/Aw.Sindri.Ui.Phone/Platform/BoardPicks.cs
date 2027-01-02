namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Which boards of one computer the person opens. Only ids are kept: a board's name stays out of the phone's settings.</summary>
/// <param name="Recent">The boards that were opened last, the newest first.</param>
/// <param name="Favorites">The boards that lead the picker, in the order they were starred.</param>
public sealed record BoardPicks(IReadOnlyList<string> Recent, IReadOnlyList<string> Favorites)
{
    /// <summary>How many opened boards are remembered.</summary>
    internal const int MostRecent = 5;

    /// <summary>Gets what a new computer starts with.</summary>
    public static BoardPicks None { get; } = new([], []);

    /// <summary>A board was opened.</summary>
    /// <param name="board">Its id.</param>
    /// <returns>The picks with it first, or the same ones when it was first already.</returns>
    internal BoardPicks Opened(string board) => Recent is [var first, ..] && string.Equals(first, board, StringComparison.Ordinal)
        ? this
        : this with { Recent = [.. Recent.Where(b => !string.Equals(b, board, StringComparison.Ordinal)).Prepend(board).Take(MostRecent)] };

    /// <summary>The star of a board was tapped.</summary>
    /// <param name="board">Its id.</param>
    /// <returns>The picks with it starred, or no longer.</returns>
    internal BoardPicks Starred(string board) => this with
    {
        Favorites = Favorites.Contains(board, StringComparer.Ordinal)
            ? [.. Favorites.Where(b => !string.Equals(b, board, StringComparison.Ordinal))]
            : [.. Favorites, board],
    };
}
