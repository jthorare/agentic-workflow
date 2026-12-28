using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// One line of a card's history (views.db 0019 'view_board_card_history', issue 5247), keyed '&lt;card&gt;/&lt;sequence:D19&gt;' and folded from the 'board.card.*' events: every PR,
/// run, session, branch and piece of evidence the card ever had, with when and from what, and each change of its title, key, column and primary PR. A replaced PR keeps its
/// line. The lines of a card go when the card is removed.
/// </summary>
/// <param name="Card">The card.</param>
/// <param name="Board">Its board.</param>
/// <param name="Sequence">The ledger sequence of the event behind the line.</param>
/// <param name="At">When it happened.</param>
/// <param name="Actor">Who recorded it ('human:cli', 'service:host').</param>
/// <param name="Change">What changed.</param>
/// <param name="Target">What a link, a primary change or a conflict names ('pr:owner/name#42', 'run:&lt;id&gt;'); null for the other changes, and for a primary PR taken away.</param>
/// <param name="From">What made the link (a run, a session, a person's note), or null.</param>
/// <param name="Replaced">The PR a new primary PR replaced ('owner/name#41'), or null.</param>
/// <param name="HeldBy">The card that holds the target of a conflict, or null.</param>
/// <param name="Title">The card's title after an add or an update, or null.</param>
/// <param name="IssueKey">The issue key after an add or an update, or null.</param>
/// <param name="Column">The column after an add, a move or a reopen, or null.</param>
/// <param name="Reason">Why it was reopened, or null.</param>
/// <param name="HandsOff">The flag after a hands-off change, or null.</param>
public sealed record BoardCardHistoryRow(
    BoardCardId Card,
    BoardId Board,
    long Sequence,
    DateTimeOffset At,
    string Actor,
    BoardCardChange Change,
    string? Target = null,
    string? From = null,
    string? Replaced = null,
    BoardCardId? HeldBy = null,
    string? Title = null,
    string? IssueKey = null,
    string? Column = null,
    string? Reason = null,
    bool? HandsOff = null)
{
    /// <summary>The <see cref="Reason"/> of the line an explicit rename left.</summary>
    public const string RenameReason = "renamed";

    /// <summary>The row's key.</summary>
    /// <param name="card">The card.</param>
    /// <param name="sequence">The event's sequence.</param>
    /// <returns>'&lt;card&gt;/&lt;sequence:D19&gt;'.</returns>
    public static string Key(BoardCardId card, long sequence) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{card.Value}/{sequence:D19}");

    /// <summary>Whether the line says its card holds its target: a link, a primary PR set, or a card added with a PR.</summary>
    /// <returns>True for an add, a link or a primary change that names a target.</returns>
    public bool IsHold() => Target is not null && Change is BoardCardChange.Added or BoardCardChange.Linked or BoardCardChange.Primary;
}
