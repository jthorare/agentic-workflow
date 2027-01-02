using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a card says about its parent and its subtasks.</summary>
/// <param name="Line">The quiet line on the card; empty when there is nothing to say.</param>
/// <param name="Summary">The head of the panel's list: the count and the time of the last read.</param>
/// <param name="Rows">The subtasks.</param>
internal sealed record BoardFamily(string Line, string Summary, IReadOnlyList<BoardSubtaskRow> Rows)
{
    /// <summary>A card with neither.</summary>
    public static BoardFamily None { get; } = new(string.Empty, string.Empty, []);

    /// <summary>Whether the card has a line.</summary>
    public bool HasLine => Line.Length > 0;

    /// <summary>Whether the panel has subtasks to list.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>What a served card says.</summary>
    /// <param name="card">The card.</param>
    /// <param name="now">The time now: a read from another day shows its date.</param>
    /// <returns>Its line and its list.</returns>
    public static BoardFamily Of(BoardCardView card, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(card);
        var parent = card.PartOf is { } key ? Labels.BoardPartOf(BoardText.Clean(key)) : string.Empty;
        if (card.Subtasks is not { } subtasks)
        {
            return parent.Length == 0 ? None : new(parent, string.Empty, []);
        }

        var count = subtasks.Total > 0 ? Labels.BoardSubtasksDone(subtasks.Done, subtasks.Total) : string.Empty;
        var summary = count.Length > 0 && subtasks.SyncedAt is { } at ? Labels.BoardSubtasksAsOf(count, ReadTime(at, now)) : count;
        return new(string.Join(" · ", new[] { count, parent }.Where(static part => part.Length > 0)), summary, [.. subtasks.Children.Select(Row)]);
    }

    private static string ReadTime(DateTimeOffset at, DateTimeOffset now) =>
        at.ToLocalTime().Date == now.ToLocalTime().Date ? StatusText.Clock(at) : at.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.InvariantCulture);

    private static BoardSubtaskRow Row(BoardSubtaskView child)
    {
        var duplicate = string.Equals(child.StateType, "duplicate", StringComparison.Ordinal);
        var canceled = duplicate || string.Equals(child.StateType, "canceled", StringComparison.Ordinal);
        var state = canceled ? duplicate ? Labels.BoardSubtaskDuplicate : Labels.BoardSubtaskNotCounted : BoardText.Clean(child.State);
        var board = BoardText.Clean(child.Board);
        return new(
            BoardText.Clean(child.Title), board.Length == 0 ? state : Labels.BoardSubtaskOn(state, board),
            string.Equals(child.StateType, "completed", StringComparison.Ordinal), string.Equals(child.StateType, "started", StringComparison.Ordinal), canceled);
    }
}
