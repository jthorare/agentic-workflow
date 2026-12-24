namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Maps a Linear issue's workflow state type (<c lang="text">triage</c>, <c lang="text">backlog</c>, <c lang="text">unstarted</c>, <c lang="text">started</c>,
/// <c lang="text">completed</c>, <c lang="text">canceled</c>) to a column on a Sindri board (issue 5524).
/// </summary>
public static class BoardLinearColumnMap
{
    private const string Backlog = "Backlog";
    private const string ToDo = "To Do";
    private const string InProgress = "In Progress";
    private const string Done = "Done";

    /// <summary>
    /// Resolves the target column for a Linear issue on a board. Returns <see langword="null"/> when a canceled issue is not yet on the board (so sync skips it)
    /// or when the board has no columns.
    /// </summary>
    /// <param name="stateType">The Linear state type word (case-insensitive), or null.</param>
    /// <param name="columns">The board's columns, left to right.</param>
    /// <param name="alreadyOnBoard">True when the issue already has a card on the board.</param>
    /// <returns>The exact column name from <paramref name="columns"/>, or null to skip.</returns>
    public static string? Map(string? stateType, IReadOnlyList<string> columns, bool alreadyOnBoard)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Count == 0)
        {
            return null;
        }

        if (Finished(stateType))
        {
            return alreadyOnBoard ? Find(columns, Done) ?? columns[^1] : null;
        }

        return (stateType?.Trim().ToLowerInvariant()) switch
        {
            "started" => Find(columns, InProgress) ?? columns[0],
            "triage" or "backlog" or "unstarted" => Find(columns, Backlog) ?? Find(columns, ToDo) ?? columns[0],
            _ => columns[0],
        };
    }

    /// <summary>Whether a Linear state type ends the work: completed, canceled or duplicate.</summary>
    /// <param name="stateType">The state type word (case-insensitive), or null.</param>
    /// <returns>True for a finished issue.</returns>
    public static bool Finished(string? stateType)
    {
        var word = stateType?.Trim();
        return string.Equals(word, "canceled", StringComparison.OrdinalIgnoreCase)
            || string.Equals(word, "completed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(word, "duplicate", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The column of an open issue on an assigned-to-me board: a started state named like a review goes to In Review, an unstarted one to To Do.</summary>
    /// <param name="stateName">The state's name, or null.</param>
    /// <param name="stateType">The state's type word.</param>
    /// <param name="columns">The board's columns, left to right.</param>
    /// <returns>The column, or null when the board has none.</returns>
    public static string? MapOpen(string? stateName, string? stateType, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var review = stateName?.Contains("review", StringComparison.OrdinalIgnoreCase) == true;
        return stateType?.Trim().ToLowerInvariant() switch
        {
            "started" when review && Find(columns, BoardPrOnlyCard.InReview) is { } inReview => inReview,
            "unstarted" when Find(columns, ToDo) is { } toDo => toDo,
            _ => Map(stateType, columns, alreadyOnBoard: true),
        };
    }

    private static string? Find(IReadOnlyList<string> columns, string wanted)
    {
        foreach (var column in columns)
        {
            if (string.Equals(column, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return column;
            }
        }

        return null;
    }
}
