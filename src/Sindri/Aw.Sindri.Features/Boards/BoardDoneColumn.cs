namespace Aw.Sindri.Features.Boards;

/// <summary>Which of a board's columns holds finished work. The app draws a card in one of the same four names as done.</summary>
internal static class BoardDoneColumn
{
    private static readonly string[] _names = ["Done", "Merged", "Shipped", "Closed"];

    /// <summary>Whether a column's name says its cards are finished.</summary>
    public static bool Is(string column) => _names.Contains(column, StringComparer.OrdinalIgnoreCase);

    /// <summary>The column a finished card goes to: 'Done', or the last one of a board without it; null when the board has none.</summary>
    public static string? Of(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "Done", StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[^1] : null);
}
