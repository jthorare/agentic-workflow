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

        return (stateType?.Trim().ToLowerInvariant()) switch
        {
            "canceled" => alreadyOnBoard ? Find(columns, Done) ?? columns[^1] : null,
            "completed" => Find(columns, Done) ?? columns[^1],
            "started" => Find(columns, InProgress) ?? columns[0],
            "unstarted" => Find(columns, ToDo) ?? columns[0],
            "triage" or "backlog" => Find(columns, Backlog) ?? columns[0],
            _ => columns[0],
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
