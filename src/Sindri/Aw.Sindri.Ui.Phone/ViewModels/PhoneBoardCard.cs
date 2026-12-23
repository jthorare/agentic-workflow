namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One card of a column. Its texts come from issues and pull requests, and are shown as plain text.</summary>
/// <param name="Title">The title.</param>
/// <param name="Chips">What Sindri says about it: the issue, the pull request, its checks, a run. Nothing is guessed.</param>
/// <param name="Moves">The columns it can move to; none for a card that Sindri only shows.</param>
internal sealed record PhoneBoardCard(string Title, IReadOnlyList<PhoneChip> Chips, IReadOnlyList<PhoneChoice> Moves) : IListed
{
    /// <summary>Gets which card it is. It stays the same while its texts change.</summary>
    public required string Id { get; init; }

    string IListed.Summary => string.Join(" · ", Chips.Select(static c => c.Text));

    /// <summary>Gets everything it shows and does, as one text: a read that gives the same leaves the card on the screen alone.</summary>
    internal string Key => string.Join('\n', [Of, Title, .. Chips.Select(static c => $"{c.Tone}:{c.Text}"), .. Moves.Select(static m => m.Label)]);

    /// <summary>Gets which version of which card it is, for one that can be moved: a move names both.</summary>
    internal string Of { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the card can be moved.</summary>
    public bool CanMove => Moves.Count > 0;
}
