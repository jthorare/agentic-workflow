using Aw.Sindri.Ui.Api.Boards;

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
    /// <returns>Its line and its list.</returns>
    public static BoardFamily Of(BoardCardView card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return None;
    }
}
