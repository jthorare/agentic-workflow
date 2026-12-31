using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which of a board's columns holds finished work. The app draws a card in one of the same four names as done.</summary>
internal static class BoardDoneColumn
{
    private static readonly string[] _names = ["Done", "Merged", "Shipped", "Closed"];

    /// <summary>Whether a column's name says its cards are finished.</summary>
    public static bool Is(string column) => _names.Contains(column, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether cards in <paramref name="column"/> of a board with <paramref name="columns"/> are finished: by its name, or because it is the last one.</summary>
    public static bool Finished(string column, IReadOnlyList<string> columns) =>
        Is(column) || (columns.Count > 0 && string.Equals(column, columns[^1], StringComparison.OrdinalIgnoreCase));

    /// <summary>The column a finished card goes to: 'Done', or the last one of a board without it; null when the board has none.</summary>
    public static string? Of(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "Done", StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[^1] : null);

    /// <summary>
    /// When <paramref name="card"/> entered the finished column it stands in, from its history. An edit, an archive and a move between two finished columns don't change it, so a
    /// run that started later is one Done itself started. Null when the history doesn't say.
    /// </summary>
    public static DateTimeOffset? Since(BoardCardRow card, IEnumerable<BoardCardHistoryRow> lines)
    {
        DateTimeOffset? since = null;
        foreach (var line in lines.Where(static l => l.Column is not null).OrderBy(static l => l.Sequence))
        {
            // why: a board's last column may have any name, so the column the card stands in counts as finished too
            var finished = line.Column is { } column && (Is(column) || string.Equals(column, card.Column, StringComparison.OrdinalIgnoreCase));
            since = finished ? since ?? line.At : null;
        }

        return since;
    }

    /// <summary>Reads the card's history for <see cref="Since(BoardCardRow, IEnumerable{BoardCardHistoryRow})"/>.</summary>
    public static async ValueTask<Result<DateTimeOffset?>> Since(BoardCardRow card, IBoardViewReader views, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Results.Success(Since(card, lines.Value));
    }
}
