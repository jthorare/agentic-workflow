namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One card of a column. Its texts come from issues and pull requests, and are shown as plain text.</summary>
/// <param name="Title">The title.</param>
/// <param name="Chips">What Sindri says about it: the issue, the pull request, its checks, a run. Nothing is guessed.</param>
/// <param name="Moves">The columns it can move to; none for a card that Sindri only shows.</param>
internal sealed record PhoneBoardCard(string Title, IReadOnlyList<PhoneChip> Chips, IReadOnlyList<PhoneChoice> Moves)
{
    /// <summary>Gets a value indicating whether the card can be moved.</summary>
    public bool CanMove => Moves.Count > 0;
}
