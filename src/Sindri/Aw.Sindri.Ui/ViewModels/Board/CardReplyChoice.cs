namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One answer button of a card's question.</summary>
/// <param name="Value">What is sent.</param>
/// <param name="Text">The choice as shown.</param>
/// <param name="Recommended">True for the choice the asker recommends.</param>
/// <param name="CanChoose">False while an answer is being sent.</param>
internal sealed record CardReplyChoice(string Value, string Text, bool Recommended, bool CanChoose)
{
    /// <summary>One button per served choice.</summary>
    /// <param name="choices">The choices as served.</param>
    /// <param name="recommended">The one the asker recommends, or null.</param>
    /// <param name="canChoose">False while an answer is being sent.</param>
    /// <returns>The buttons.</returns>
    internal static IReadOnlyList<CardReplyChoice> Of(IEnumerable<string> choices, string? recommended, bool canChoose) =>
        [.. choices.Select(c => new CardReplyChoice(c, BoardText.Clean(c), string.Equals(c, recommended, StringComparison.Ordinal), canChoose))];

    /// <summary>The button's label.</summary>
    public string Label => Recommended ? Text + " (recommended)" : Text;
}
