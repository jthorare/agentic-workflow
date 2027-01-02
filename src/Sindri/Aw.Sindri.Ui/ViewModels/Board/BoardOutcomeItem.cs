using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One verified outcome on the top line, in its menu and in the finished board's list; a click opens its card.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Title">The card's title, cleaned.</param>
/// <param name="Headline">What changed, cleaned.</param>
/// <param name="Text">The metric with its two values.</param>
/// <param name="Delta">The difference, or empty.</param>
internal sealed record BoardOutcomeItem(string Card, string Title, string Headline, string Text, string Delta)
{
    /// <summary>True when there is a difference to show.</summary>
    public bool HasDelta => Delta.Length > 0;

    /// <summary>The whole item for a screen reader and the tooltip.</summary>
    public string Name => $"{Title}: {Headline}. {Text}{(HasDelta ? $" ({Delta})" : string.Empty)}";

    /// <summary>The menu's line.</summary>
    public string MenuText => $"{Title}: {Text}";

    /// <summary>The item of a proven card, or null when it has no comparison.</summary>
    /// <param name="read">What the card proved.</param>
    /// <returns>The item.</returns>
    internal static BoardOutcomeItem? Of(BoardCardOutcomeView read) =>
        read.Outcome is { } outcome && string.Equals(read.Status, "proven", StringComparison.Ordinal)
            ? new BoardOutcomeItem(read.Card, BoardText.Clean(read.CardTitle), BoardText.Clean(outcome.Headline), Line(outcome), BoardText.Clean(outcome.Delta))
            : null;

    /// <summary>A comparison in one line.</summary>
    /// <param name="outcome">The comparison, as served.</param>
    /// <returns>"Page weight 65.8 KB → 9.4 KB".</returns>
    internal static string Line(ProofOutcomeView outcome) => $"{BoardText.Clean(outcome.Metric)} {Values(outcome)}";

    /// <summary>A comparison's two values with their unit.</summary>
    /// <param name="outcome">The comparison, as served.</param>
    /// <returns>"65.8 KB → 9.4 KB".</returns>
    internal static string Values(ProofOutcomeView outcome)
    {
        var unit = BoardText.Clean(outcome.Unit) is { Length: > 0 } word ? " " + word : string.Empty;
        return $"{BoardText.Clean(outcome.Before)}{unit} → {BoardText.Clean(outcome.After)}{unit}";
    }
}
